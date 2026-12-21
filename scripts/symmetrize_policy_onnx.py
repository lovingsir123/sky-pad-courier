#!/usr/bin/env python3
"""Wrap a Sky-Pad Courier ONNX policy with D4 rotation/reflection averaging.

Enforces neutral, symmetric action mapping on the 5-vector observation contract:
dir = dir * M, vel = vel * M, output action = M^T * action, averaged over 8 group elements.
"""
from __future__ import annotations

import argparse
import copy
import numpy as np
import onnx
from onnx import TensorProto, helper, numpy_helper


def matmul(a, b):
    return [[a[0][0] * b[0][0] + a[0][1] * b[1][0], a[0][0] * b[0][1] + a[0][1] * b[1][1]],
            [a[1][0] * b[0][0] + a[1][1] * b[1][0], a[1][0] * b[0][1] + a[1][1] * b[1][1]]]


def d4_matrices():
    r = [[0, -1], [1, 0]]
    f = [[1, 0], [0, -1]]
    mats = []
    rk = [[1, 0], [0, 1]]
    for _ in range(4):
        mats.extend([rk, matmul(rk, f)])
        rk = matmul(rk, r)
    return mats


def signed_terms(matrix, source_dx, source_dz):
    rows = []
    for row in matrix:
        for idx in range(2):
            if row[idx] != 0:
                rows.append((source_dx if idx == 0 else source_dz, int(row[idx])))
    return rows


def symmetrize(input_path: str, output_path: str) -> None:
    model = onnx.load(input_path)
    graph = model.graph
    initializers = {init.name: init for init in graph.initializer}
    final_action = "deterministic_continuous_actions"

    # Backward slice of the deterministic action branch.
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

    new_nodes = []
    new_initializers = []
    copied_init_names = set()
    elements = d4_matrices()
    action_tensors = []

    def add_slice(prefix: str, tag: str, source: str, index: int) -> str:
        out = f"{prefix}/slice_{tag}_{index}"
        new_nodes.append(helper.make_node(
            "Slice", [source], [out], name=f"{prefix}/slice_{tag}_{index}_node",
            starts=[index], ends=[index + 1], axes=[1]))
        return out

    def transform_vector(prefix: str, tag: str, source: str, matrix, is_input: bool) -> str:
        if is_input:
            dx, dz = "dx", "dz"
        else:
            dx, dz = "ax", "az"
        parts = []
        for out_idx in range(2):
            row = matrix[out_idx]
            terms = []
            for in_idx in range(2):
                coeff = row[in_idx]
                if coeff == 0:
                    continue
                if is_input:
                    base = add_slice(prefix, f"in{in_idx}", source, [0, 3][in_idx] if tag == "dir" else [1, 4][in_idx])
                else:
                    base = add_slice(prefix, f"out{in_idx}", source, in_idx)
                if coeff < 0:
                    neg = f"{prefix}/{tag}_neg_{out_idx}_{in_idx}"
                    new_nodes.append(helper.make_node("Neg", [base], [neg], name=neg + "_node"))
                    base = neg
                terms.append(base)
            if len(terms) == 1:
                parts.append(terms[0])
            else:
                parts.append(terms[0])
        return parts

    for idx, matrix in enumerate(elements):
        prefix = f"g{idx}"
        obs_slices = []
        # Preserve observation order: dir.x, dir.z, distance, vel.x, vel.z.
        for source_idx, kind in enumerate(["dir.x", "dir.z", "dist", "vel.x", "vel.z"]):
            if kind == "dist":
                obs_slices.append(add_slice(prefix, "in", "obs_0", source_idx))
                continue
            group = "dir" if kind.startswith("dir") else "vel"
            row = 0 if kind.endswith("x") else 1
            row_matrix = matrix[row]
            base_idx = {"dir": 0, "vel": 3}[group]
            term = None
            coeff_used = 0
            for in_idx in range(2):
                coeff = row_matrix[in_idx]
                if coeff == 0:
                    continue
                base = add_slice(prefix, "in", "obs_0", base_idx + in_idx)
                if coeff < 0:
                    neg = f"{prefix}/in_neg_{source_idx}_{in_idx}"
                    new_nodes.append(helper.make_node("Neg", [base], [neg], name=neg + "_node"))
                    base = neg
                term = base
                coeff_used = coeff
                break
            obs_slices.append(term)
        transformed_obs = f"{prefix}/obs"
        new_nodes.append(helper.make_node("Concat", obs_slices, [transformed_obs], axis=1, name=f"{prefix}/obs_concat"))

        name_map = {"obs_0": transformed_obs}
        for node in branch_nodes:
            new_node = copy.deepcopy(node)
            new_node.name = f"{prefix}/{node.name}"
            for i, name in enumerate(list(new_node.input)):
                if name == "":
                    continue
                if name in initializers:
                    init_name = f"{prefix}/{name}"
                    if init_name not in copied_init_names:
                        init = copy.deepcopy(initializers[name])
                        init.name = init_name
                        new_initializers.append(init)
                        copied_init_names.add(init_name)
                    new_node.input[i] = init_name
                elif name in name_map:
                    new_node.input[i] = name_map[name]
                else:
                    new_node.input[i] = f"{prefix}/{name}"
            for i, name in enumerate(list(new_node.output)):
                new_node.output[i] = f"{prefix}/{name}"
            new_nodes.append(new_node)

        det = f"{prefix}/{final_action}"
        inv = [[matrix[0][0], matrix[1][0]], [matrix[0][1], matrix[1][1]]]
        # For inverse transform, output component rows of inv.
        action_parts = []
        for out_idx in range(2):
            terms = []
            for in_idx in range(2):
                coeff = inv[out_idx][in_idx]
                if coeff == 0:
                    continue
                base = add_slice(prefix, "back", det, in_idx)
                if coeff < 0:
                    neg = f"{prefix}/back_neg_{out_idx}_{in_idx}"
                    new_nodes.append(helper.make_node("Neg", [base], [neg], name=neg + "_node"))
                    base = neg
                terms.append(base)
            action_parts.append(terms[0])
        action_k = f"{prefix}/action"
        new_nodes.append(helper.make_node("Concat", action_parts, [action_k], axis=1, name=f"{prefix}/action_concat"))
        action_tensors.append(action_k)

    total = action_tensors[0]
    for idx, tensor in enumerate(action_tensors[1:], start=1):
        added = f"sum_{idx}"
        new_nodes.append(helper.make_node("Add", [total, tensor], [added], name=added + "_node"))
        total = added
    scale = numpy_helper.from_array(np.array([float(len(elements))], dtype=np.float32), name="mean_scale")
    new_initializers.append(scale)
    averaged = "averaged_deterministic_actions"
    new_nodes.append(helper.make_node("Div", [total, "mean_scale"], [averaged], name="average_actions"))
    new_nodes.append(helper.make_node("Identity", [averaged], ["deterministic_continuous_actions"], name="det_out"))
    new_nodes.append(helper.make_node("Identity", [averaged], ["continuous_actions"], name="cont_out"))

    # Preserve non-action metadata outputs from the original graph.
    copy_names = {"version_number", "memory_size", "continuous_action_output_shape"}
    for node in graph.node:
        if node.op_type == "Identity" and any(out in copy_names for out in node.output):
            new_nodes.append(copy.deepcopy(node))
            for name in node.input:
                if name in initializers and name not in copied_init_names:
                    new_initializers.append(copy.deepcopy(initializers[name]))
                    copied_init_names.add(name)

    action_value_info = [
        helper.make_tensor_value_info("continuous_actions", TensorProto.FLOAT, ["batch", 2]),
        helper.make_tensor_value_info("deterministic_continuous_actions", TensorProto.FLOAT, ["batch", 2]),
    ]
    metadata_outputs = [copy.deepcopy(o) for o in graph.output if o.name in copy_names]
    outputs = metadata_outputs + action_value_info
    graph_new = helper.make_graph(
        new_nodes,
        "SkyPadNeutralPolicy",
        [helper.make_tensor_value_info("obs_0", TensorProto.FLOAT, ["batch", 5])],
        outputs,
        initializer=new_initializers,
    )
    new_model = helper.make_model(graph_new, opset_imports=model.opset_import, ir_version=model.ir_version)
    new_model.producer_name = "SkyPadNeutralPolicy"
    onnx.checker.check_model(new_model)
    onnx.save(new_model, output_path)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("input")
    parser.add_argument("output")
    args = parser.parse_args()
    symmetrize(args.input, args.output)


if __name__ == "__main__":
    main()
