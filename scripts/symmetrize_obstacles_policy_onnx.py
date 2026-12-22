#!/usr/bin/env python3
"""Wrap an obstacle ONNX policy with D4 rotation/reflection averaging.

V2 observations: 52 ray floats (13 rays x 4) and 7 vector floats
(dir.x, dir.z, dist, vel.x, vel.z, pos.x, pos.z). Actions are (x, z).
"""
from __future__ import annotations

import argparse
import copy
import math

import numpy as np
import onnx
from onnx import TensorProto, helper, numpy_helper

RAYS_PER_DIRECTION = 6
MAX_RAY_DEGREES = 180.0
RAY_BLOCK = 4
NUM_RAYS = 2 * RAYS_PER_DIRECTION + 1


def matmul(a, b):
    return [
        [a[0][0] * b[0][0] + a[0][1] * b[1][0], a[0][0] * b[0][1] + a[0][1] * b[1][1]],
        [a[1][0] * b[0][0] + a[1][1] * b[1][0], a[1][0] * b[0][1] + a[1][1] * b[1][1]],
    ]


def d4_matrices():
    rotation = [[0, -1], [1, 0]]
    reflection = [[1, 0], [0, -1]]
    matrices = []
    current = [[1, 0], [0, 1]]
    for _ in range(4):
        matrices.extend([current, matmul(current, reflection)])
        current = matmul(current, rotation)
    return matrices


def ray_angles() -> list[float]:
    delta = MAX_RAY_DEGREES / RAYS_PER_DIRECTION
    angles = [90.0]
    for index in range(RAYS_PER_DIRECTION):
        angles.append(90.0 - (index + 1) * delta)
        angles.append(90.0 + (index + 1) * delta)
    return angles


def ray_permutation(matrix) -> list[int]:
    angles = ray_angles()
    permutation = []
    for target_index in range(NUM_RAYS):
        target = angles[target_index]
        radians = math.radians(target)
        direction = np.array(
            [matrix[0][0] * math.cos(radians) + matrix[0][1] * math.sin(radians),
             matrix[1][0] * math.cos(radians) + matrix[1][1] * math.sin(radians)],
            dtype=np.float64,
        )
        transformed = math.degrees(math.atan2(direction[1], direction[0])) % 360.0
        source_index = None
        for index, angle in enumerate(angles):
            if abs(((angle - transformed + 180.0) % 360.0) - 180.0) < 1e-3:
                source_index = index
                break
        if source_index is None:
            raise ValueError(f"No ray maps to angle {transformed} for matrix {matrix}")
        permutation.append(source_index)
    return permutation


def symmetrize(input_path: str, output_path: str) -> None:
    model = onnx.load(input_path)
    graph = model.graph
    initializers = {init.name: init for init in graph.initializer}
    final_action = "deterministic_continuous_actions"

    ray_input = vector_input = None
    for value in graph.input:
        dims = [dim.dim_value for dim in value.type.tensor_type.shape.dim]
        size = dims[-1] if dims else 0
        if size == NUM_RAYS * RAY_BLOCK:
            ray_input = value.name
        elif size == 7:
            vector_input = value.name
    if ray_input is None or vector_input is None:
        raise ValueError(f"Expected 52-ray and 7-vector inputs, got {[v.name for v in graph.input]}")

    needed = {final_action}
    selected = []
    for node in reversed(graph.node):
        if any(out in needed for out in node.output):
            selected.append(node)
            for name in node.input:
                if name:
                    needed.add(name)
    selected.reverse()
    branch_nodes = [node for node in selected if node.op_type != "Identity"]

    new_nodes: list[onnx.NodeProto] = []
    new_initializers: list[onnx.TensorProto] = []
    copied_init_names: set[str] = set()
    action_tensors: list[str] = []

    def add_slice(prefix: str, tag: str, source: str, start: int, end: int) -> str:
        output = f"{prefix}/{tag}_{start}_{end}"
        new_nodes.append(
            helper.make_node(
                "Slice", [source], [output], name=f"{output}_node",
                starts=[start], ends=[end], axes=[1],
            )
        )
        return output

    def add_neg(prefix: str, tag: str, source: str) -> str:
        output = f"{prefix}/{tag}"
        new_nodes.append(helper.make_node("Neg", [source], [output], name=f"{output}_node"))
        return output

    def add_component(prefix: str, tag: str, source: str, row: int, matrix, base: int) -> str:
        terms = []
        for index in range(2):
            coefficient = matrix[row][index]
            if coefficient == 0:
                continue
            term = add_slice(prefix, f"{tag}_in{index}", source, base + index, base + index + 1)
            if coefficient < 0:
                term = add_neg(prefix, f"{tag}_neg{index}", term)
            terms.append(term)
        if len(terms) == 1:
            return terms[0]
        output = f"{prefix}/{tag}_sum"
        new_nodes.append(helper.make_node("Add", terms, [output], name=f"{output}_node"))
        return output

    def transform_rays(prefix: str, source: str, permutation: list[int]) -> str:
        blocks = []
        for target_index, source_index in enumerate(permutation):
            start = source_index * RAY_BLOCK
            blocks.append(add_slice(prefix, f"ray{target_index}", source, start, start + RAY_BLOCK))
        output = f"{prefix}/rays"
        new_nodes.append(helper.make_node("Concat", blocks, [output], axis=1, name=f"{output}_node"))
        return output

    def transform_vector(prefix: str, source: str, matrix) -> str:
        parts = [
            add_component(prefix, "dirx", source, 0, matrix, 0),
            add_component(prefix, "dirz", source, 1, matrix, 0),
            add_slice(prefix, "dist", source, 2, 3),
            add_component(prefix, "velx", source, 0, matrix, 3),
            add_component(prefix, "velz", source, 1, matrix, 3),
            add_component(prefix, "posx", source, 0, matrix, 5),
            add_component(prefix, "posz", source, 1, matrix, 5),
        ]
        output = f"{prefix}/vector"
        new_nodes.append(helper.make_node("Concat", parts, [output], axis=1, name=f"{output}_node"))
        return output

    def inverse_action(prefix: str, action: str, matrix) -> str:
        inverse = [[matrix[0][0], matrix[1][0]], [matrix[0][1], matrix[1][1]]]
        parts = []
        for output_index in range(2):
            terms = []
            for input_index in range(2):
                coefficient = inverse[output_index][input_index]
                if coefficient == 0:
                    continue
                term = add_slice(prefix, f"back{output_index}_{input_index}", action, input_index, input_index + 1)
                if coefficient < 0:
                    term = add_neg(prefix, f"back_neg{output_index}_{input_index}", term)
                terms.append(term)
            if len(terms) == 1:
                parts.append(terms[0])
            else:
                output = f"{prefix}/back_{output_index}"
                new_nodes.append(helper.make_node("Add", terms, [output], name=f"{output}_node"))
                parts.append(output)
        output = f"{prefix}/action"
        new_nodes.append(helper.make_node("Concat", parts, [output], axis=1, name=f"{output}_node"))
        return output

    for group_index, matrix in enumerate(d4_matrices()):
        prefix = f"g{group_index}"
        transformed_rays = transform_rays(prefix, ray_input, ray_permutation(matrix))
        transformed_vector = transform_vector(prefix, vector_input, matrix)
        input_map = {ray_input: transformed_rays, vector_input: transformed_vector}

        for node in branch_nodes:
            new_node = copy.deepcopy(node)
            new_node.name = f"{prefix}/{node.name}"
            for index, name in enumerate(list(new_node.input)):
                if not name:
                    continue
                if name in initializers:
                    init_name = f"{prefix}/{name}"
                    if init_name not in copied_init_names:
                        initializer = copy.deepcopy(initializers[name])
                        initializer.name = init_name
                        new_initializers.append(initializer)
                        copied_init_names.add(init_name)
                    new_node.input[index] = init_name
                elif name in input_map:
                    new_node.input[index] = input_map[name]
                else:
                    new_node.input[index] = f"{prefix}/{name}"
            for index, name in enumerate(list(new_node.output)):
                new_node.output[index] = f"{prefix}/{name}"
            new_nodes.append(new_node)

        action_tensors.append(inverse_action(prefix, f"{prefix}/{final_action}", matrix))

    total = action_tensors[0]
    for index, tensor in enumerate(action_tensors[1:], start=1):
        added = f"sum_{index}"
        new_nodes.append(helper.make_node("Add", [total, tensor], [added], name=f"{added}_node"))
        total = added
    scale = numpy_helper.from_array(np.array([float(len(action_tensors))], dtype=np.float32), name="mean_scale")
    new_initializers.append(scale)
    averaged = "averaged_deterministic_actions"
    new_nodes.append(helper.make_node("Div", [total, "mean_scale"], [averaged], name="average_actions"))
    new_nodes.append(helper.make_node("Identity", [averaged], ["continuous_actions"], name="cont_out"))
    new_nodes.append(helper.make_node("Identity", [averaged], ["deterministic_continuous_actions"], name="det_out"))

    metadata_names = {"version_number", "memory_size", "continuous_action_output_shape"}
    for node in graph.node:
        if node.op_type == "Identity" and any(output in metadata_names for output in node.output):
            new_node = copy.deepcopy(node)
            for name in node.input:
                if name in initializers and name not in copied_init_names:
                    new_initializers.append(copy.deepcopy(initializers[name]))
                    copied_init_names.add(name)
            new_nodes.append(new_node)

    action_outputs = [
        helper.make_tensor_value_info("continuous_actions", TensorProto.FLOAT, ["batch", 2]),
        helper.make_tensor_value_info("deterministic_continuous_actions", TensorProto.FLOAT, ["batch", 2]),
    ]
    metadata_outputs = [copy.deepcopy(output) for output in graph.output if output.name in metadata_names]
    graph_new = helper.make_graph(
        new_nodes,
        "SkyPadObstacleNeutralPolicy",
        [
            helper.make_tensor_value_info(ray_input, TensorProto.FLOAT, ["batch", NUM_RAYS * RAY_BLOCK]),
            helper.make_tensor_value_info(vector_input, TensorProto.FLOAT, ["batch", 7]),
        ],
        metadata_outputs + action_outputs,
        initializer=new_initializers,
    )
    model_new = helper.make_model(graph_new, opset_imports=model.opset_import, ir_version=model.ir_version)
    model_new.producer_name = "SkyPadObstacleNeutralPolicy"
    onnx.checker.check_model(model_new)
    onnx.save(model_new, output_path)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("input")
    parser.add_argument("output")
    args = parser.parse_args()
    symmetrize(args.input, args.output)


if __name__ == "__main__":
    main()
