# 0. System Directives for the Coding Agent (Read First)

* **Objective:** Build the **Obstacle Avoidance** expansion (**Sky-Pad Courier v2 — Hazard Pillars**) inside the existing Unity 6 project **`GC14_MLAgents_MoveToTarget_PPO`** using headless **Unity CLI** (`-batchmode`) execution. The agent must navigate around solid hazard pillars without touching them or falling off the platform.
* **Isolation & Safety Rules (Mandatory):**
  1. **Do NOT modify or break `Assets/Scenes/MLAgents_MoveToTarget.unity` or the `MoveToTarget` behavior.** All new scripts, prefabs, scenes, `.onnx` models, and YAML configs must live in isolated paths (`Assets/Scripts/Obstacles/`, `Assets/Scenes/MLAgents_SkyPad_Obstacles.unity`, Behavior Name: **`MoveToTargetObstacles`**).
  2. **Code-First Execution:** Write all runtime C# scripts, Editor Builders, Validators, YAML configs, and Python helper scripts first before performing validation, smoke testing, and debugging in **Phase 6**.
  3. **Inspect local package headers before locking API calls:** check `Library/PackageCache/com.unity.ml-agents@*/Runtime/Sensors/RayPerceptionSensorComponent3D.cs` and `BehaviorParameters.cs` to verify exact serialized property names (`m_RaysPerDirection`, `m_MaxRayDegrees`, `m_DetectableTags`, `m_RayLength`, `m_SphereCastRadius`, `m_RayLayerMask`, `m_UseBatchedRaycasts`, and `ModelAsset` vs legacy `NNModel`).
  4. **Inspect existing project code first:** read existing scripts (`MoveToTargetAgent.cs`, `EpisodeOutcome.cs`, `EpisodeMetricsLogger.cs`) to match namespaces, conventions, and avoid compilation conflicts.
  5. **Prevent modal dialogs in batchmode:** use built-in **`UnityEngine.UI.Text`** for any new HUD instead of TextMeshPro.

---

# 1. Game Design Document (GDD) — *Sky-Pad Courier v2: Hazard Avoidance*

## 1.1 Concept Summary
* **Expansion Title:** *Sky-Pad Courier v2 — Hazard Pillars*
* **New Scene:** `Assets/Scenes/MLAgents_SkyPad_Obstacles.unity`
* **New Behavior Name:** `MoveToTargetObstacles`
* **Core Fantasy & Gameplay:** The courier *Hover-Drone* now flies across a floating landing pad populated with **high-voltage Hazard Pillars**. The drone must never touch a pillar or fall off the platform edge. To reach the *Energy Beacon*, it must **detect obstacles from a distance and actively steer around them**.
* **Extended RL Loop:**
  `[Vector Obs (7 floats) + 360° Ray Perception Sensor (52 floats)] -> PPO Policy -> Continuous Action (Move X, Move Z) -> Reward / Hazard Penalty -> Learning`

## 1.2 New Arena Elements & Open-Source Visual/Audio Design (CC0)
All elements include **automatic primitive fallbacks** when `Assets/ThirdParty/` is empty.

| Element | Gameplay Role | Planned External Assets (`Assets/ThirdParty/`) | Primitive Fallback (Auto via CLI) | Physics & Layer Rules |
| :--- | :--- | :--- | :--- | :--- |
| **Hazard Obstacle (`Hazard Pillar`, 3–4 units)** | **Forbidden touch** — immediate failure & episode reset | Kenney *Space Station Kit* / Quaternius *Modular Sci-Fi* (pillar/barrel/generator, CC0) | Tall `Cylinder` or `Cube` (`1.0 × 1.6 × 1.0`, effective radius `0.5`), bright red/orange (`#FF3B30`) + warning base strip | Tag **`Obstacle`**, Layer **`Obstacle`**, solid root `Collider` **`isTrigger = false`** (no `Rigidbody`), **0 colliders on `Visual` child** |
| **Agent (`Hover-Drone`)** | Courier unit with 360° raycast vision | Existing drone mesh from baseline | Existing primitive + **`TrailRenderer`** + Scene View Raycast Gizmos | Tag **`Agent`**, Layer **`Agent`** (excluded from `RayLayerMask` to prevent self-hits) |
| **Target (`Energy Beacon`)** | Goal triggering `+1.0` reward | Existing beacon mesh from baseline | Existing neon-green primitive (`#00FF7F`) | Tag **`Target`**, Layer **`Target`**, root `Collider` **`isTrigger = true`** |
| **Ground (`Sky-Pad`)** | 10×10 unit platform (`-5..+5`) | Existing grid texture | `Plane` scale `(1, 1, 1)` + 4 non-collider flash border strips | Layer **`Ground`** (excluded from `RayLayerMask`) |
| **Audio Hazard Hit** | SFX when drone touches a pillar | Kenney *Sci-Fi Sounds* / *Interface Sounds* (`error_002` / laser, CC0) | Nullable silent-safe | Auto-muted when `Time.timeScale > 1.5f` or `Application.isBatchMode` |

## 1.3 Simulation States & Reward / Penalty Rules
| State / Event | Trigger Condition | Reward Value | Visual Feedback (`ObstacleFeedbackController`) | Audio (only if `timeScale <= 1.5`) |
| :--- | :--- | :--- | :--- | :--- |
| **Episode Begin** | Start or post-reset | `0.0` | Clear `TrailRenderer`; randomize `Agent`, `Target`, and `3–4 Obstacles` with guaranteed solvable clearance | Optional spawn SFX |
| **Running Step** | Every `FixedUpdate` / step | **`-0.001`** *(baseline)* | `TrailRenderer` draws avoidance curve | Hover loop (pitch scaled by speed) |
| **Reach Target (`Success`)** | `OnTriggerEnter` tag `Target` | **`SetReward(+1.0)`** | Flash border **green** `0.25s`, `EndEpisode()` | Success SFX |
| **Touch Obstacle (`ObstacleHit`)** | `OnCollisionEnter` tag `Obstacle` | **`SetReward(-1.0)`** | Flash border **orange-red** `0.25s` + flash hit pillar, `EndEpisode()` | Hazard zap / error SFX |
| **Fall Off Arena (`Fall`)** | `localPosition.y < -0.5f` | **`SetReward(-1.0)`** | Flash border **dark red** `0.25s`, `EndEpisode()` | Fall SFX |
| **Timeout (`Timeout`)** | `StepCount` hits `MaxStep` (`600`) | Accumulated step penalties | Flash border **yellow** `0.25s`, auto-reset | Optional timeout SFX |

## 1.4 Guaranteed-Solvable Spawn Rules (Anti-Unfair Spawn)
1. **Effective Radii:** Agent radius = `0.5`, Obstacle radius = `0.5`.
2. **Minimum Center-to-Center Distances:**
   * `Agent` ↔ `Target`: **`>= 3.5`** units.
   * `Obstacle` ↔ `Agent`: **`>= 2.0`** units (`1.0` unit clear gap at spawn).
   * `Obstacle` ↔ `Target`: **`>= 2.0`** units (keeps target accessible).
   * `Obstacle` ↔ `Obstacle`: **`>= 2.4`** units (`1.4` unit clear gap — wide enough for a `1.0` unit drone).
3. **Arena Margin:** Obstacle `X, Z` clamped to **`[-3.2, +3.2]`** so at least **`1.3`** units remain between any pillar edge and the cliff (`±5.0`).
4. **Forced Interposition (Curriculum — 50% probability):** On half of training episodes, place Obstacle #0 near the straight line between `Agent` and `Target` (while respecting all clearance rules) so the agent reliably practices steering around blockers.

## 1.5 Optional Experiment Comparison Matrix
| Parameter | `ObsA_Sparse` (Baseline Obstacle) | `ObsB_Shaped` (Proximity Shaping / Alternative) |
| :--- | :--- | :--- |
| `Parallel Arenas` | `9` (`Grid 3×3`, spacing `18` units) | `9` (`Grid 3×3`, spacing `18` units) |
| `Obstacle Count` | `3` dynamic pillars (randomized each episode) | `3` dynamic pillars (randomized each episode) |
| `RayPerceptionSensor3D` | `13` rays (`RaysPerDirection=6`, `MaxRayDegrees=180`), `RayLength=5.5` | `13` rays (`RaysPerDirection=6`, `MaxRayDegrees=180`), `RayLength=5.5` |
| **`Reward Design`** | Pure sparse (`+1.0` Target, `-1.0` Obstacle/Fall, `-0.001` Step) | Add **Proximity Penalty** (`-0.002`/step if surface gap `< 0.55` units) *or* compare static vs random pillars |
| `Max Step` | `600` | `600` |
| `Trainer Max Steps` | `1,000,000` | `1,000,000` |

---

# 2. Technical Design Document (TDD) — Architecture & ML-Agents Contract

## 2.1 Additional Directory Structure
```text
GC14_MLAgents_MoveToTarget_PPO/
├── Assets/
│   ├── Prefabs/
│   │   └── SkyPadObstacleArea.prefab        # Reusable 1-arena prefab for 3x3 grid
│   ├── Models/
│   │   ├── ObsA_Sparse.onnx
│   │   └── ObsB_Shaped.onnx
│   ├── Scenes/
│   │   ├── MLAgents_MoveToTarget.unity      # [LOCKED - DO NOT MODIFY]
│   │   └── MLAgents_SkyPad_Obstacles.unity  # [NEW - EXPANSION SCENE]
│   └── Scripts/
│       ├── Obstacles/
│       │   ├── ObstacleEpisodeOutcome.cs
│       │   ├── ObstacleArenaSpawner.cs
│       │   ├── MoveToTargetObstacleAgent.cs
│       │   ├── ObstacleMetricsLogger.cs
│       │   ├── ObstacleFeedbackController.cs
│       │   └── ObstacleHudController.cs
│       └── Editor/
│           ├── SkyPadObstacleBuilder.cs
│           └── SkyPadObstacleValidator.cs
├── config/
│   ├── obstacles_exp_a.yaml
│   └── obstacles_exp_b.yaml
├── scripts/
│   ├── run_obstacles_training.ps1
│   ├── run_obstacles_training.sh
│   └── compare_obstacles.py
└── Logs/
```

## 2.2 Observation Architecture: `VectorSensor` + `RayPerceptionSensorComponent3D`
1. **Vector Observation (`CollectObservations` -> `VectorObservationSize = 7`):**
   * `0`: `dir.x` (unit horizontal X direction to Target, `-1..1`)
   * `1`: `dir.z` (unit horizontal Z direction to Target, `-1..1`)
   * `2`: `Mathf.Clamp01(distance / 12f)` (normalized distance to Target)
   * `3`: `rb.linearVelocity.x`
   * `4`: `rb.linearVelocity.z`
   * `5`: `Mathf.Clamp(transform.localPosition.x / 5f, -1f, 1f)` (normalized X edge awareness)
   * `6`: `Mathf.Clamp(transform.localPosition.z / 5f, -1f, 1f)` (normalized Z edge awareness)
2. **Ray Perception Sensor 3D (`RayPerceptionSensorComponent3D`):**
   * Attached to `Agent` root (or `SensorRig` child at local offset `(0, 0, 0)`).
   * **`DetectableTags`**: `["Target", "Obstacle"]` (`numDetectableTags = 2`).
   * **`RaysPerDirection`**: `6` -> `1 + 2 * 6 = 13` rays.
   * **`MaxRayDegrees`**: `180` -> full 360° coverage (required because rotation is frozen).
   * **`RayLength`**: `5.5f`.
   * **`SphereCastRadius`**: `0.2f`.
   * **`StartVerticalOffset` / `EndVerticalOffset`**: `0f` / `0f`.
   * **`ObservationStacks`**: `1`.
   * **`RayLayerMask`**: **ONLY** layers `Target` and `Obstacle` (MUST exclude `Agent` and `Ground`).
   * **`UseBatchedRaycasts`**: `true`.
   * **Automatic Ray Observation Size:**
     $$\text{Ray Obs} = 1 \times (1 + 2 \times 6) \times (2 + 2) = 52 \text{ floats}$$
   * **Total Policy Input:** `7 (Vector) + 52 (Ray) = 59 floats` (handled automatically by ML-Agents — **do NOT set `VectorObservationSize` to `59`**).
3. **Global Physics Check:** `Physics.queriesHitTriggers` **MUST be `true`** so rays detect the trigger `Target`.
4. **Cross-Arena Isolation:** Grid spacing is **`18.0f`**. Maximum ray reach from arena corner (`4.0 + 5.5 = 9.5f`) is strictly less than the nearest neighboring arena edge (`18.0 - 5.0 = 13.0f`).

## 2.3 New C# Module Specifications (`Assets/Scripts/Obstacles/`)

### A. `ObstacleEpisodeOutcome.cs`
* `public enum ObstacleEpisodeOutcome { Success, ObstacleHit, Fall, Timeout }`
* `public readonly struct ObstacleEpisodeStats`: `EpisodeIndex`, `Outcome`, `Steps`, `CumulativeReward`, `MinObstacleClearance`, `DurationSeconds`, `RunLabel`, `ModeLabel`.

### B. `ObstacleArenaSpawner.cs`
* Attached to each `SkyPadObstacleArea` root.
* Serialized config: `obstacleCount = 3`, `agentTargetMinDist = 3.5f`, `obstacleAgentMinDist = 2.0f`, `obstacleTargetMinDist = 2.0f`, `obstaclePairMinDist = 2.4f`, `agentTargetSpawnRange = 4.0f`, `obstacleSpawnRange = 3.2f`, `spawnY = 0.5f`, `obstacleHeight = 1.6f`, `useForcedInterposition = true`, `interpositionProbability = 0.5f`, `useStaticObstacles = false`, `maxSampleAttempts = 40`.
* Methods:
  * `public void RandomizeLayout()`: randomizes `Agent`, `Target`, and obstacles respecting clearance rules; falls back to a guaranteed-solvable diagonal preset if `maxSampleAttempts` is exceeded.
  * `public float GetMinSurfaceDistanceToObstacles(Vector3 agentLocalPos, float agentRadius = 0.5f, float obstacleRadius = 0.5f)`: supports proximity shaping and clearance metrics.

### C. `MoveToTargetObstacleAgent.cs`
* Constants: `BEHAVIOR_NAME = "MoveToTargetObstacles"`, `VECTOR_OBS_SIZE = 7`, `ACTION_COUNT = 2`, `DEFAULT_MAX_STEP = 600`, `DEFAULT_DECISION_PERIOD = 5`.
* Serialized fields: `arenaSpawner`, `targetTransform`, `moveForce = 16f`, `fallThresholdY = -0.5f`, `targetReward = 1.0f`, `obstaclePenalty = -1.0f`, `fallPenalty = -1.0f`, `stepPenalty = -0.001f`, `enableProximityPenalty = false`, `proximityThreshold = 0.55f`, `proximityPenaltyPerStep = -0.002f`, `experimentLabel = "ObsA_Sparse"`, `areaId = 0`.
* Key logic:
  * `OnEpisodeBegin()`: detect `Timeout` via `episodeEndedExplicitly` flag; reset `rb.linearVelocity`, `rb.angularVelocity`, and `localRotation`; call `arenaSpawner.RandomizeLayout()`; reset `minClearanceThisEpisode`; emit `OnEpisodeReset`.
  * `CollectObservations`: exact `7` floats.
  * `OnActionReceived`: clamp actions to `[-1, 1]`, apply `rb.AddForce`, add `stepPenalty`, apply optional proximity penalty if `surfaceDist < proximityThreshold`, detect fall (`localPosition.y < -0.5f`).
  * `OnCollisionEnter`: guard `!episodeEndedExplicitly`; on tag `"Obstacle"`, call `SetReward(obstaclePenalty)`, emit `ObstacleHit`, call `EndEpisode()`.
  * `OnTriggerEnter`: guard `!episodeEndedExplicitly`; on tag `"Target"`, call `SetReward(targetReward)`, emit `Success`, call `EndEpisode()`.
  * `Heuristic`: read `Input.GetAxisRaw("Horizontal")` and `Input.GetAxisRaw("Vertical")`.
  * Helper `ConfigureReferences(ObstacleArenaSpawner spawner, Transform target, int id)`.

### D. `ObstacleMetricsLogger.cs` (`ObstacleStatsAggregator`)
* **Single singleton `ObstacleStatsAggregator`** collects `OnEpisodeCompleted` from all 9 parallel arenas and writes to one thread-safe CSV file (`Logs/obs_eval_{runLabel}_{mode}.csv`) to prevent `IOException` file locking.
* CSV Header: `timestamp_iso,run_label,mode,area_id,episode,outcome,steps,cumulative_reward,min_clearance,duration_sec,step_penalty,proximity_enabled`.
* Tracks: `Success %`, `Obstacle Hit %`, `Fall %`, `Timeout %`, `Avg Steps (Success Only)`, and `Avg Min Clearance`.

### E. `ObstacleFeedbackController.cs` & `ObstacleHudController.cs`
* **Feedback:** uses `MaterialPropertyBlock` to flash border renderers (Green = Success, Orange-Red = ObstacleHit, Dark Red = Fall, Yellow = Timeout) + flash hit obstacle + `TrailRenderer.Clear()` on reset + audio safety gate (`Time.timeScale > 1.5f || Application.isBatchMode`).
* **HUD (`UnityEngine.UI.Text`):** displays `Mode`, `Experiment Label`, `Arenas`, `Episodes`, `Success %`, `Hit Obstacle %`, `Fall %`, `Timeout %`, `Avg Steps`, `Last Reward`.

## 2.4 Editor Automation & Validator (`Assets/Scripts/Editor/`)

### A. `SkyPadObstacleBuilder.cs`
1. **`BuildObstaclesScene()`**:
   * Registers tags (`Target`, `Obstacle`, `Agent`) and user layers (`Agent`, `Target`, `Obstacle`, `Ground`) into free slots `8–31` in `TagManager.asset`.
   * Sets `Physics.queriesHitTriggers = true`.
   * Builds `SkyPadObstacleArea` prefab at `Assets/Prefabs/SkyPadObstacleArea.prefab`.
   * Duplicates prefab into a **3×3 Grid (9 arenas)** spaced `18.0f` units apart (`X, Z` at `-18, 0, +18`) in `Assets/Scenes/MLAgents_SkyPad_Obstacles.unity` with `areaId = 0..8`.
   * Adds `ObstacleStatsAggregator`, `Directional Light`, overview camera, and single HUD `Canvas`.
2. **`ConfigureObstaclesFromCli()`**:
   * CLI flags: `-runLabel`, `-obstacleCount`, `-stepPenalty`, `-proximityPenalty <true|false>`, `-staticObstacles <true|false>`, `-maxStep`, `-decisionPeriod`, `-singleArea <true|false>`, `-behaviorType`, `-modelPath`.
3. **`BuildObstaclesTrainerExecutable()`**:
   * Builds `Builds/SkyPadObstaclesTrainer/` executable for fast `--no-graphics` training.

### B. `SkyPadObstacleValidator.cs`
Static method **`ValidateObstaclesScene()`** checks `[PASS]` / `[FAIL]` (exit code `1` on critical failure):
* `MLAgents_MoveToTarget.unity` remains intact.
* Required tags and layers exist.
* `Physics.queriesHitTriggers == true`.
* Every arena has `>= 3` obstacles tagged `Obstacle` with `isTrigger == false` and zero colliders on `Visual` children.
* `Target` has `isTrigger == true` on layer `Target`.
* `Agent` is on layer `Agent` with `BehaviorName == "MoveToTargetObstacles"`, `VectorObservationSize == 7`, `ContinuousActions == 2`, `MaxStep == 600`, `DecisionPeriod == 5`, `TakeActionsBetweenDecisions == true`.
* `RayPerceptionSensorComponent3D`: `DetectableTags` contains `Target` and `Obstacle`, `RaysPerDirection == 6`, `MaxRayDegrees == 180`, `RayLength == 5.5f`, `RayLayerMask` includes `Target | Obstacle` and excludes `Agent | Ground`.
* Grid spacing (`>= 18.0f`) > `2 * RayLength + 5.0f` (`16.0f`).
* Runs **100-iteration Edit-mode spawner stress test** verifying zero clearance violations.
* In `InferenceOnly` mode, verifies `BehaviorParameters.Model != null`.

## 2.5 Training YAML Configuration (`config/obstacles_exp_a.yaml`)
```yaml
behaviors:
  MoveToTargetObstacles:
    trainer_type: ppo
    hyperparameters:
      batch_size: 256
      buffer_size: 8192
      learning_rate: 0.0003
      beta: 0.005
      epsilon: 0.2
      lambd: 0.95
      num_epoch: 3
      learning_rate_schedule: linear
    network_settings:
      normalize: true
      hidden_units: 256
      num_layers: 2
    reward_signals:
      extrinsic:
        gamma: 0.99
        strength: 1.0
    max_steps: 1000000
    time_horizon: 64
    summary_freq: 20000
```

---

# 3. Coding Agent Execution Order (Code-First -> Debugging Last)

## Phase 1 — Inspect Existing Project & Local Packages
1. Check `Assets/Scripts/`, `Packages/manifest.json`, and `ProjectSettings/TagManager.asset`.
2. Inspect `Library/PackageCache/com.unity.ml-agents@*/Runtime/Sensors/RayPerceptionSensorComponent3D.cs` and `BehaviorParameters.cs`.

## Phase 2 — Write All Obstacle Runtime C# Scripts
1. `Assets/Scripts/Obstacles/ObstacleEpisodeOutcome.cs`
2. `Assets/Scripts/Obstacles/ObstacleArenaSpawner.cs`
3. `Assets/Scripts/Obstacles/MoveToTargetObstacleAgent.cs`
4. `Assets/Scripts/Obstacles/ObstacleMetricsLogger.cs`
5. `Assets/Scripts/Obstacles/ObstacleFeedbackController.cs`
6. `Assets/Scripts/Obstacles/ObstacleHudController.cs`

## Phase 3 — Write Editor Builder & Validator C#
1. `Assets/Scripts/Editor/SkyPadObstacleBuilder.cs`
2. `Assets/Scripts/Editor/SkyPadObstacleValidator.cs`

## Phase 4 — Write YAML Configs & Helper Scripts
1. `config/obstacles_exp_a.yaml` and `config/obstacles_exp_b.yaml`.
2. `scripts/run_obstacles_training.ps1` / `.sh`.
3. `scripts/compare_obstacles.py`.

## Phase 5 — Build Scene & Prefab via Unity CLI
```bash
"<UNITY_EXE>" -batchmode -quit -projectPath "." -executeMethod SkyPadObstacleBuilder.BuildObstaclesScene -logFile "Logs/unity_obs_build.log"
"<UNITY_EXE>" -batchmode -quit -projectPath "." -executeMethod SkyPadObstacleBuilder.ConfigureObstaclesFromCli -runLabel ObsA_Sparse -obstacleCount 3 -stepPenalty -0.001 -proximityPenalty false -staticObstacles false -maxStep 600 -decisionPeriod 5 -singleArea false -behaviorType Default -logFile "Logs/unity_obs_configA.log"
```

## Phase 6 — FINAL STEP: Debugging, Validation, & Smoke Test
1. **Audit logs:** check `Logs/unity_obs_build.log` for `error CS`, `Exception`, `MissingReferenceException`, or `obsolete`.
2. **Run validator:**
   ```bash
   "<UNITY_EXE>" -batchmode -quit -projectPath "." -executeMethod SkyPadObstacleValidator.ValidateObstaclesScene -logFile "Logs/unity_obs_validate.log"
   ```
   Confirm all checks print `[PASS]` and exit code `0`.
3. **Run PPO smoke test (`10,000` steps):** confirm shapes `[7, ...]` + `[52, ...]` with no `ValueError`, no `IOException` file locks, and output `results/ObsSmoke/MoveToTargetObstacles.onnx`.
4. **Troubleshooting Matrix:**
   * *Agent ignores pillars:* verify `RayLength = 5.5f`, `SphereCastRadius = 0.2f`, and `Obstacle` bit in `RayLayerMask`.
   * *Agent spins/freezes in fear:* exclude `Agent` and `Ground` layers from `RayLayerMask`.
   * *Rays miss `Target`:* set `Physics.queriesHitTriggers = true`.
   * *Blind behind/sides:* set `MaxRayDegrees = 180` and `RaysPerDirection = 6`.
   * *`IOException` on CSV:* route all writes through the single `ObstacleStatsAggregator` singleton.
   * *9 drones move together during demo:* run `ConfigureObstaclesFromCli -singleArea true` before recording `HeuristicOnly` or `InferenceOnly`.
5. **Final Training & Evaluation:** run `ObsA_Sparse` (1,000,000 steps) and optional `ObsB_Shaped`, inspect TensorBoard (`localhost:6006`), evaluate 100 episodes with `-singleArea true -behaviorType InferenceOnly`, and run `python scripts/compare_obstacles.py`.