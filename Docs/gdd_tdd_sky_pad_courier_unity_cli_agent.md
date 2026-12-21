# Game Design Document (GDD) & Technical Design Document (TDD)
## Project: `GC14_MLAgents_MoveToTarget_PPO` — *Sky-Pad Courier*

> **Mode:** Code-First Execution → Debugging & Validation in the Final Phase  
> **Target Executor:** Autonomous Coding Agent with **Unity CLI** (`-batchmode`) + Python `mlagents-learn`  
> **Engine & Stack:** Unity 6 (`6000.0+`) · `com.unity.ml-agents` (4.x + Inference Engine) · Python `3.10.12` · `mlagents==1.1.0` · PPO

---

# 0. System Directives for the Coding Agent (Read First)

* **Objective:** Build the complete Unity 6 project **`GC14_MLAgents_MoveToTarget_PPO`** (*Sky-Pad Courier* theme) purely through source files and headless **Unity CLI** (`-batchmode`) automation.
* **Mandatory Code-First Rules:**
  1. **Write all source files first** (Runtime C#, Editor Automation C#, YAML configs, runner scripts, Python comparator, `CREDITS.md`, `README_RUNBOOK.md`) before performing deep validation or iterative bug fixing.
  2. **Do not pause to request manual Unity Inspector clicks.** All scene assembly, tag creation, material generation, HUD wiring, `BehaviorParameters`, and `DecisionRequester` setup must be executed via static methods in `Assets/Scripts/Editor/` invoked through `-executeMethod`.
  3. **Inspect local package headers before referencing version-sensitive APIs:** check namespaces inside `Library/PackageCache/com.unity.ml-agents@*/` (e.g., `ModelAsset` in Inference Engine vs. legacy `NNModel`, plus `ActionSpec` and `BehaviorParameters` signatures) so generated code compiles cleanly against the installed version.
  4. **Never violate the mandatory RL contract** on scene `MLAgents_MoveToTarget`: exactly **5 vector observations**, **2 continuous actions**, **Reward `+1.0` / `-1.0` / `-0.001` baseline**, **Max Step `500`**, **Decision Period `5`**, **Behavior Name `MoveToTarget`**.
  5. **Avoid modal popups in `-batchmode`:** use legacy **`UnityEngine.UI.Text`** with built-in font (`LegacyRuntime.ttf` / `Arial.ttf`) for the HUD so Unity never hangs waiting for *TextMeshPro Essential Resources* import.
  6. **All debugging, log auditing, scene validation, smoke testing, and error fixing happen in Phase 6 (the final step).**

---

# 1. Game Design Document (GDD) — *Sky-Pad Courier*

## 1.1 Concept Summary
* **Project Name:** `GC14_MLAgents_MoveToTarget_PPO`
* **Theme:** *Sky-Pad Courier* — an autonomous hovering courier drone learning to glide toward an *Energy Beacon* across an unguarded floating landing pad.
* **Genre / Type:** 3D Autonomous Navigation · Reinforcement Learning Sandbox (Single-Agent Continuous Control).
* **Core RL Loop:** `Observation (5 floats) → PPO Policy → Action (Move X, Move Z) → Reward/Penalty → Policy Update`.
* **Core Goal:** Reach the target as fast and efficiently as possible without falling off the platform edges or exceeding `500` steps.

## 1.2 Arena Elements & Open-Source / CC0 Asset Plan
All visual and audio assets use free/open-source sources placed in `Assets/ThirdParty/` **optionally, with automatic primitive fallbacks**. If `Assets/ThirdParty/` is empty during build, the builder generates a high-contrast arena from Unity primitives so the training pipeline is never blocked.

| Element | Gameplay Role | Planned Open-Source Assets (`Assets/ThirdParty/`) | Automatic Primitive Fallback (CLI) | Physics Rules |
| :--- | :--- | :--- | :--- | :--- |
| **Ground (`Sky-Pad`)** | Flat 10×10 platform (`X, Z` from `-5` to `+5`), no guardrails | Kenney *Prototype Textures* (dark grid 1024×1024, CC0) / ambientCG Metal `1K-JPG` | `Plane` scale `(1, 1, 1)`, dark slate material + thin hazard border strips *(non-collider)* | Static `MeshCollider`, no `Rigidbody` |
| **Agent (`Hover-Drone`)** | RL-controlled courier unit | Kenney *Space Kit* / Quaternius *Ultimate Space Kit* (`.fbx`/`.obj`, CC0) | Flat electric-blue `Cylinder` (`#00BFFF`) + visor/ring child + **`TrailRenderer`** | `Rigidbody` (gravity ON, Freeze Rotation X/Y/Z) + 1 simple root `BoxCollider`/`SphereCollider`; **0 colliders in `Visual` child** |
| **Target (`Energy Beacon`)** | Goal point triggering `+1.0` reward | Kenney *Space Station Kit* modular beacon (`.fbx`/`.obj`, CC0) | Neon-green `Cylinder` (`#00FF7F`) + semi-transparent vertical beacon beam | Root `Collider` with **`isTrigger = true`** and tag **`Target`**; **0 colliders in `Visual` child** |
| **Skybox / Lighting** | Clear silhouette contrast for demo video | Poly Haven equirectangular HDRI (CC0) | Procedural Skybox + `Directional Light` at 50° | Non-interactive |
| **Audio SFX & Hover** | Feedback for success, fall, timeout, and speed | Kenney *Interface Sounds* / *Sci-Fi Sounds* (CC0); hover loop from OpenGameArt/Freesound (verify CC0 vs. CC BY) | Null-safe silent fallback (`AudioClip` nullable, zero errors if missing) | **Auto-muted when `Time.timeScale > 1.5f` or `Application.isBatchMode`** |

## 1.3 Simulation States & Visual/Audio Feedback
| Event / State | Trigger Condition | Reward | Visual Feedback (`SkyPadFeedbackController`) | Audio Feedback (`timeScale <= 1.5` only) |
| :--- | :--- | :--- | :--- | :--- |
| **Episode Begin (Reset)** | Simulation start or post-episode reset | `0.0` | Clear `TrailRenderer` (`Clear()`); randomize `Agent` and `Target` positions (min distance `2.0`, range `-4.0` to `+4.0`); zero out `linearVelocity` & `angularVelocity` | Optional spawn SFX (`drop_001`) |
| **Running / Moving** | Every `FixedUpdate` / step | `-0.001` (Baseline) or configured `stepPenalty` | `TrailRenderer` draws cyan path (Baseline) or orange path (Modified) | Looping *hover* audio; pitch & volume scaled by `linearVelocity.magnitude` |
| **Success** | `OnTriggerEnter` with tag `Target` | `SetReward(+1.0)` | Flash border/floor **green** for `0.25s`, record `Success`, `EndEpisode()` | Success SFX (`confirmation_001`) |
| **Fall Failure** | `transform.localPosition.y < -0.5f` | `SetReward(-1.0)` | Flash border/floor **red** for `0.25s`, record `Fall`, `EndEpisode()` | Failure SFX (`error_001`) |
| **Timeout** | `StepCount` reaches `MaxStep` (`500`) | Accumulated step penalties only (reset triggers next `OnEpisodeBegin`) | Flash border/floor **yellow** for `0.25s`, record `Timeout` | Optional timeout SFX |

## 1.4 Mandatory Experiment Matrix (Training A vs. Training B)
| Parameter | Training A — `ExpA_Baseline` | Training B — `ExpB_Modified` | Experimental Rationale |
| :--- | :--- | :--- | :--- |
| `Behavior Name` | `MoveToTarget` | `MoveToTarget` | Identical for fair comparison |
| `Observation Space` | `5` | `5` | Meets assignment specification |
| `Action Space` | `2` continuous (`-1` to `+1`) | `2` continuous (`-1` to `+1`) | Move X, Move Z |
| `Max Step` | `500` | `500` | Required episode limit |
| `Decision Period` | `5` (`TakeActionsBetweenDecisions = true`) | `5` (`TakeActionsBetweenDecisions = true`) | Smooth, responsive control |
| **`Step Penalty`** | **`-0.001`** | **`-0.005`** *(applied via CLI configurator)* | Tests time pressure: `-0.005` makes 200 steps equal the fall penalty (`-1.0`), forcing aggressive direct paths while exposing potential *overshoot* or reward-hacking behavior |
| `Trainer` & `max_steps` | `PPO` · `500000` | `PPO` · `500000` | Consistent across runs |

*Note:* Optional extensions (3×3 Parallel Training Areas, Obstacles + `Ray Perception Sensor 3D`, Moving Target) must live in a separate scene (`MLAgents_SkyPad_V2.unity`) **only after** `MLAgents_MoveToTarget` passes all mandatory checks.

## 1.5 Success Criteria & Video Demo Deliverables
The implementation must support all required proof points:
1. Environment hierarchy (`TrainingArea`, `Ground`, `Agent`, `Target`) and Inspector configuration.
2. Clear view/explanation of 5 Observations, 2 Actions, Reward/Penalty, and Episode (`Max Step = 500`).
3. Working **Heuristic Only** mode with WASD/Arrow keys (movement, target hit, fall, reset).
4. Terminal recording of `mlagents-learn` and TensorBoard curves (`Cumulative Reward`, `Episode Length`, `Policy/Entropy`).
5. Quantitative & qualitative comparison of **Training A vs. Training B** (training time, cumulative reward, success rate, avg steps, path stability via `TrailRenderer`) backed by CSV logs + TensorBoard.
6. Working **Inference Only** mode using `.onnx` without Python trainer across varied target positions.

---

# 2. Technical Design Document (TDD) — Unity 6 + Unity CLI

## 2.1 Tech Stack & Compatibility Constraints
* **Engine:** Unity 6 (`6000.0+`), 3D template (URP or Built-in — material creation script must detect active shader `Universal Render Pipeline/Lit` and fall back to `Standard`).
* **Unity Package:** `com.unity.ml-agents` (`4.x`, includes Inference Engine `2.2.1+`).
* **Unity 6 Physics API:** Always use **`rb.linearVelocity`** and `rb.angularVelocity` (never obsolete `rb.velocity`).
* **Input Handling:** Set `Active Input Handling` to **`Both`** (`activeInputHandler: 2` in `ProjectSettings/ProjectSettings.asset`) so `Input.GetAxisRaw("Horizontal"/"Vertical")` works without throwing `InvalidOperationException`.
* **Python Trainer Stack:** Python `3.10.12` (conda env `mlagents`), `mlagents==1.1.0`, `tensorboard`.
* **Unity CLI Pattern:** `-batchmode -quit -projectPath "." -executeMethod <Class.StaticMethod> -logFile <path>` (use `-logFile -` to stream to stdout; add `-stackTraceLogType Full` during Phase 6 debugging).

## 2.2 Project Directory Structure
```text
GC14_MLAgents_MoveToTarget_PPO/
├── Assets/
│   ├── Materials/                    # Auto-generated by Builder
│   ├── Models/                       # Copied *.onnx (ExpA_Baseline.onnx, ExpB_Modified.onnx)
│   ├── Scenes/
│   │   ├── MLAgents_MoveToTarget.unity
│   │   └── MLAgents_SkyPad_V2.unity  (optional bonus phase)
│   ├── Scripts/
│   │   ├── Core/
│   │   │   ├── EpisodeOutcome.cs
│   │   │   ├── MoveToTargetAgent.cs
│   │   │   └── EpisodeMetricsLogger.cs
│   │   ├── Visuals/
│   │   │   ├── SkyPadFeedbackController.cs
│   │   │   └── SkyPadHudController.cs
│   │   └── Editor/
│   │       ├── SkyPadProjectBuilder.cs
│   │       └── SkyPadSceneValidator.cs
│   └── ThirdParty/                   # Optional CC0/CC BY assets (no third-party scripts)
│       ├── Audio/
│       ├── Models/
│       └── Textures/
├── Builds/                           # Optional headless trainer build (--no-graphics)
├── config/
│   ├── exp_a_baseline.yaml
│   └── exp_b_modified.yaml
├── Logs/                             # CSV evaluation logs & Unity CLI logs
├── results/                          # mlagents-learn & TensorBoard outputs
├── scripts/
│   ├── run_training.ps1
│   ├── run_training.sh
│   └── compare_results.py
├── CREDITS.md
└── README_RUNBOOK.md
```

## 2.3 Single-Source-of-Truth RL Contract
| Contract Item | Exact Value | Defined In |
| :--- | :--- | :--- |
| `BehaviorName` | `"MoveToTarget"` | `MoveToTargetAgent.BEHAVIOR_NAME` |
| `VectorObservationSize` | `5` (`NumStackedVectorObservations = 1`) | `MoveToTargetAgent.OBSERVATION_SIZE = 5` |
| Obs `0` | `dir.x` (unit vector X toward target, `-1..1`) | `CollectObservations` |
| Obs `1` | `dir.z` (unit vector Z toward target, `-1..1`) | `CollectObservations` |
| Obs `2` | `Mathf.Clamp01(distance / maxArenaDistance)` (`maxArenaDistance = 12f`) | `CollectObservations` |
| Obs `3` | `rb.linearVelocity.x` | `CollectObservations` |
| Obs `4` | `rb.linearVelocity.z` | `CollectObservations` |
| `ActionSpec` | `0` discrete branches, **`2` continuous actions** (`[-1f, +1f]`: `moveX`, `moveZ`) | `OnActionReceived` & `Heuristic` |
| Movement Force | `rb.AddForce(new Vector3(moveX, 0f, moveZ) * moveForce, ForceMode.Force)` (`moveForce = 15f`) | `OnActionReceived` |
| Target / Fall Reward | `SetReward(+1.0f)` / `SetReward(-1.0f)` | `OnTriggerEnter` / `transform.localPosition.y < -0.5f` |
| Step Penalty | `AddReward(stepPenalty)` (`-0.001f` Baseline, `-0.005f` Modified) | Inspector `[SerializeField]` / CLI builder |
| Episode Termination | Target / Fall / `MaxStep` (`500`) | `EndEpisode()` + timeout flag in `OnEpisodeBegin()` |
| `DecisionRequester` | `DecisionPeriod = 5`, `TakeActionsBetweenDecisions = true` | Added automatically by Builder |

*Important Timeout Detection Detail:* When ML-Agents hits `MaxStep`, it invokes `OnEpisodeBegin()` directly without calling `EndEpisode()` from user code. Maintain `private bool episodeEndedExplicitly;`: if `OnEpisodeBegin()` runs (after the very first episode) while `episodeEndedExplicitly == false`, emit `EpisodeOutcome.Timeout` via `OnEpisodeCompleted` before resetting counters.

## 2.4 C# Module Specifications

### A. `Assets/Scripts/Core/EpisodeOutcome.cs`
* `public enum EpisodeOutcome { Success, Fall, Timeout }`
* `public readonly struct EpisodeStats` containing: `int EpisodeIndex`, `EpisodeOutcome Outcome`, `int Steps`, `float CumulativeReward`, `float DurationSeconds`, `string RunLabel`, `string ModeLabel`.

### B. `Assets/Scripts/Core/MoveToTargetAgent.cs`
* `public class MoveToTargetAgent : Agent` with `[RequireComponent(typeof(Rigidbody))]`.
* Public constants: `BEHAVIOR_NAME = "MoveToTarget"`, `OBSERVATION_SIZE = 5`, `CONTINUOUS_ACTION_COUNT = 2`, `DEFAULT_MAX_STEP = 500`, `DEFAULT_DECISION_PERIOD = 5`.
* Serialized fields: `targetTransform`, `moveForce = 15f`, `spawnRange = 4f`, `minSpawnDistance = 2f`, `fallThresholdY = -0.5f`, `maxArenaDistance = 12f`, `targetReward = 1.0f`, `fallPenalty = -1.0f`, `stepPenalty = -0.001f`, `experimentLabel = "ExpA_Baseline"`.
* Public events: `OnEpisodeReset`, `OnEpisodeCompleted(EpisodeStats)`.
* Public getters: `CurrentModeName`, `ExperimentLabel`, `StepPenalty`, `HorizontalSpeed`.
* Helper method: `ConfigureReferences(Transform target)` so Editor Builder avoids fragile reflection.
* Implement `Initialize()`, `OnEpisodeBegin()`, `CollectObservations(VectorSensor sensor)` (with zero-distance guard against `NaN`), `OnActionReceived(ActionBuffers actions)`, `OnTriggerEnter(Collider other)`, and `Heuristic(in ActionBuffers actionsOut)`.

### C. `Assets/Scripts/Core/EpisodeMetricsLogger.cs`
* Subscribes to `MoveToTargetAgent.OnEpisodeCompleted`.
* Writes CSV logs to `Logs/eval_{safeLabel}_{mode}.csv` (prefixed `train_` when `Time.timeScale > 1.5f`).
* CSV header: `timestamp_iso,run_label,mode,episode,outcome,steps,cumulative_reward,duration_sec,step_penalty`.
* Buffered `StreamWriter` flushing every 10 episodes and on `OnDestroy` / `OnApplicationQuit`.
* Exposes aggregate counters (`TotalEpisodes`, `SuccessCount`, `FallCount`, `TimeoutCount`, `SuccessRatePercent`, `AverageSteps`, `LastReward`, `LastOutcome`) for `SkyPadHudController`.
* Logs a summary line via `Debug.Log` every 20 episodes.

### D. `Assets/Scripts/Visuals/SkyPadFeedbackController.cs`
* Subscribes to `OnEpisodeReset` and `OnEpisodeCompleted`.
* Uses **`MaterialPropertyBlock`** to flash `_BaseColor` (URP) and `_Color` (Built-in) on `indicatorRenderers` for `0.25s` without leaking material instances.
* Clears `agentTrail` on every `OnEpisodeReset`.
* **Audio Safety Gate:** skip all `PlayOneShot` calls and mute `hoverLoopSource` (`volume = 0f`) whenever `Time.timeScale > 1.5f` or `Application.isBatchMode` is `true`.

### E. `Assets/Scripts/Visuals/SkyPadHudController.cs`
* Reads live metrics from `EpisodeMetricsLogger` and `MoveToTargetAgent`.
* Updates a `UnityEngine.UI.Text` panel (auto-skipped when `Application.isBatchMode == true`).
* Displays: `Mode`, `Experiment Label`, `Step Penalty`, `Episode`, `Success Rate (%)`, `Avg Steps`, `Last Reward`, `Last Outcome`.

### F. `Assets/Scripts/Editor/SkyPadProjectBuilder.cs`
Static CLI entry points (plus `[MenuItem("SkyPad/...")]`):
1. **`BuildBaselineScene()`**:
   * Registers `"Target"` tag in `TagManager.asset`.
   * Builds `Assets/Scenes/MLAgents_MoveToTarget.unity` with `TrainingArea` (`Ground` + 4 non-collider flash border strips, `Agent` + `Visual` child with zero colliders + `TrailRenderer` + 2 `AudioSource`s + ML-Agents components, `Target` with `isTrigger = true` + tag `"Target"` + `Visual` child with zero colliders + beacon beam).
   * Adds isometric Camera (`pos (0, 9.5, -10.5)`, `rot (42, 0, 0)`), `Directional Light`, and HUD `Canvas` using legacy `UnityEngine.UI.Text`.
   * Auto-binds optional assets found in `Assets/ThirdParty/` by filename keyword (`drone/agent`, `beacon/target`, `grid/ground`, `confirm/success`, `error/fall`, `drop/reset`, `hover`); gracefully falls back to primitives if empty.
   * Sets `BehaviorParameters` (`BehaviorName`, `VectorObservationSize`, `NumStackedVectorObservations`, `ActionSpec`), `DecisionRequester` (`DecisionPeriod`, `TakeActionsBetweenDecisions`), and `MaxStep`.
   * Saves scene and registers it in `EditorBuildSettings.scenes`.
2. **`ConfigureExperimentFromCli()`**:
   * Parses custom CLI args: `-runLabel <str>`, `-stepPenalty <float>`, `-decisionPeriod <int>`, `-maxStep <int>`, `-behaviorType <Default|HeuristicOnly|InferenceOnly>`, `-modelPath <Assets/Models/xxx.onnx>`.
   * Applies settings to `Agent` in `MLAgents_MoveToTarget.unity`, binds `.onnx` asset cleanly matching the installed ML-Agents package asset type (`ModelAsset` vs. `NNModel`), and saves the scene.
3. **`BuildTrainerExecutable()`**:
   * Builds standalone executable under `Builds/SkyPadTrainer/` via `BuildPipeline.BuildPlayer` for optional headless `--env=... --no-graphics` training.

### G. `Assets/Scripts/Editor/SkyPadSceneValidator.cs`
Static entry point **`ValidateProjectAndScene()`** (run during Phase 6):
* Prints `[PASS]` / `[FAIL]` for each invariant and exits with code `1` in batchmode if any critical check fails:
  * `"Target"` tag exists and is assigned to `Target`.
  * `Target` has `Collider.isTrigger == true`.
  * Zero `Collider` components exist inside `Visual` child hierarchies of `Agent` or `Target`.
  * `Agent` has `Rigidbody` (`useGravity == true`), `MoveToTargetAgent`, `BehaviorParameters`, `DecisionRequester`.
  * `BehaviorName == "MoveToTarget"`, `VectorObservationSize == 5`, `NumStackedVectorObservations == 1`, `NumContinuousActions == 2`, `NumDiscreteActions == 0`, `MaxStep == 500`, `DecisionPeriod == 5`, `TakeActionsBetweenDecisions == true`.
  * All critical references (`targetTransform`, HUD, indicator renderers) are assigned.
  * When `BehaviorType == InferenceOnly`, `BehaviorParameters.Model != null`.
  * Checks `Active Input Handling` compatibility for `Input.GetAxisRaw`.

## 2.5 PPO Training YAML (`config/exp_a_baseline.yaml` & `config/exp_b_modified.yaml`)
```yaml
behaviors:
  MoveToTarget:
    trainer_type: ppo
    hyperparameters:
      batch_size: 128
      buffer_size: 2048
      learning_rate: 0.0003
      beta: 0.005
      epsilon: 0.2
      lambd: 0.95
      num_epoch: 3
      learning_rate_schedule: linear
    network_settings:
      normalize: false
      hidden_units: 128
      num_layers: 2
    reward_signals:
      extrinsic:
        gamma: 0.99
        strength: 1.0
    max_steps: 500000
    time_horizon: 64
    summary_freq: 10000
```

## 2.6 Supporting Scripts
* **`scripts/compare_results.py`**: parses `Logs/eval_ExpA_Baseline_*.csv` and `Logs/eval_ExpB_Modified_*.csv` (plus TensorBoard event files if available) and prints a Markdown comparison table: *Total Episodes, Success Rate (%), Fall Rate (%), Timeout Rate (%), Avg Steps (success only), Avg Cumulative Reward, Final Reward*.
* **`scripts/run_training.ps1` & `scripts/run_training.sh`**: wraps `ConfigureExperimentFromCli` → optional `BuildTrainerExecutable` → `mlagents-learn` → copy `.onnx` to `Assets/Models/` → log wall-clock duration to `Logs/training_durations.txt`.

---

# 3. Coding Agent Execution Order (Code-First → Debugging Last)

Execute these 6 phases strictly in order. **Do not enter troubleshooting until Phase 5 completes.**

## Phase 1 — Scaffolding & Dependency Inspection
1. Create the directory layout from Section 2.2.
2. Check `Packages/manifest.json` to confirm `com.unity.ml-agents` is installed (add it if missing).
3. Inspect `Library/PackageCache/com.unity.ml-agents@*/Runtime/Policies/BehaviorParameters.cs` and `ActionSpec.cs` to verify exact API signatures.

## Phase 2 — Write All Runtime C# Scripts
Write complete, compilation-ready code (no `TODO` stubs):
1. `Assets/Scripts/Core/EpisodeOutcome.cs`
2. `Assets/Scripts/Core/MoveToTargetAgent.cs`
3. `Assets/Scripts/Core/EpisodeMetricsLogger.cs`
4. `Assets/Scripts/Visuals/SkyPadFeedbackController.cs`
5. `Assets/Scripts/Visuals/SkyPadHudController.cs`

## Phase 3 — Write Editor Automation & Validator C#
1. `Assets/Scripts/Editor/SkyPadProjectBuilder.cs`
2. `Assets/Scripts/Editor/SkyPadSceneValidator.cs`

## Phase 4 — Write YAML Configs, Runner Scripts, & Docs
1. `config/exp_a_baseline.yaml` and `config/exp_b_modified.yaml`.
2. `scripts/run_training.ps1` (and/or `scripts/run_training.sh`).
3. `scripts/compare_results.py`.
4. `CREDITS.md` and `README_RUNBOOK.md`.

## Phase 5 — Headless Scene Assembly via Unity CLI
```bash
"<UNITY_EXE>" -batchmode -quit -projectPath "." -executeMethod SkyPadProjectBuilder.BuildBaselineScene -logFile "Logs/unity_build_scene.log"
```
Configure baseline experiment (`ExpA_Baseline`):
```bash
"<UNITY_EXE>" -batchmode -quit -projectPath "." -executeMethod SkyPadProjectBuilder.ConfigureExperimentFromCli -runLabel ExpA_Baseline -stepPenalty -0.001 -decisionPeriod 5 -maxStep 500 -behaviorType Default -logFile "Logs/unity_config_expA.log"
```

---

## Phase 6 — FINAL STEP: Debugging, Validation, & End-to-End Verification

### 6.1 Batchmode Compilation Audit
Inspect `Logs/unity_build_scene.log` and `Logs/unity_config_expA.log` for `error CS`, `Exception`, `MissingReferenceException`, `NullReferenceException`, or `obsolete`. Re-run with `-stackTraceLogType Full -logFile -` as needed until exit code is `0` with zero C# errors.

### 6.2 Scene & ML-Agents Integrity Validation
```bash
"<UNITY_EXE>" -batchmode -quit -projectPath "." -executeMethod SkyPadSceneValidator.ValidateProjectAndScene -logFile "Logs/unity_validate.log"
```
Require all checks `[PASS]` and exit code `0`.

### 6.3 End-to-End Python + PPO Smoke Test
1. Verify environment: `conda activate mlagents && mlagents-learn --help`.
2. Run a short smoke test (e.g., temporary `config/smoke_test.yaml` with `max_steps: 5000`):
   ```bash
   mlagents-learn config/smoke_test.yaml --env="Builds/SkyPadTrainer/SkyPadTrainer.exe" --run-id=SmokeTest --no-graphics --force
   ```
   *(Or omit `--env` and press Play in Unity Editor.)*
3. Confirm gRPC connection succeeds, zero observation-size mismatch errors (`5`), zero `NaN` warnings, episode resets fire properly, and `results/SmokeTest/MoveToTarget.onnx` is generated.

### 6.4 Quick Troubleshooting Matrix (Unity 6 + ML-Agents + CLI)
| Symptom / Error | Common Root Cause | Targeted Fix |
| :--- | :--- | :--- |
| `error CS0246: 'ModelAsset'` | Version mismatch between `com.unity.ml-agents` and Inference Engine | Align `com.unity.ml-agents` 4.x with Inference Engine `2.2.1+` in `Packages/manifest.json` and match using namespace |
| `InvalidOperationException: UnityEngine.Input` | `Active Input Handling` set to Input System only | Set `activeInputHandler: 2` (`Both`) in `ProjectSettings/ProjectSettings.asset` |
| `Rigidbody.velocity` warning/error | Deprecated API in Unity 6 | Replace with `rb.linearVelocity` |
| `-batchmode` hangs indefinitely | Modal dialog (TMP import, Save prompt, license) | Use `UnityEngine.UI.Text`, pass `-quit`, always save scenes via `EditorSceneManager.SaveScene` |
| Agent does not move | Wrong `BehaviorType`, `TakeActionsBetweenDecisions = false`, or low `moveForce` | Use `Default` (training) / `HeuristicOnly` (WASD), enable `TakeActionsBetweenDecisions`, verify `mass = 1` & low damping |
| Agent bounces off Target or misses `+1.0` | `isTrigger` unchecked, wrong tag, or leftover child `Visual` collider | Re-run `SkyPadSceneValidator`, strip all child `Visual` colliders, verify `isTrigger = true` |
| `mlagents-learn` port already in use | Stale Python/Unity process holding port `5004`/`5005` | Kill stale process or pass `--base-port=5006` |
| Python `grpcio` / `protobuf` build failure | Python version newer than `3.10.12` | Use conda env with Python `3.10.12` and `mlagents==1.1.0` |
| Crackling audio / slow training | `AudioSource` firing at `Time.timeScale = 20` | Verify `if (Time.timeScale > 1.5f || Application.isBatchMode) return;` guard in `SkyPadFeedbackController.cs` |
| Agent jumps off cliff in `ExpB_Modified` (`-0.005`) | *Reward hacking* when wandering penalty exceeds `-1.0` | Valid analytical finding for the demo! Optionally test `-0.003` or `0.0` as a secondary comparison |

### 6.5 Final Sign-Off: Full Training A & B
1. Run `ExpA_Baseline` (`stepPenalty = -0.001`, `500,000` steps) → copy `.onnx` to `Assets/Models/ExpA_Baseline.onnx`.
2. Reconfigure via `ConfigureExperimentFromCli` for `ExpB_Modified` (`stepPenalty = -0.005`, `500,000` steps) → run training → copy `.onnx` to `Assets/Models/ExpB_Modified.onnx`.
3. Inspect `tensorboard --logdir results --port 6006` for `Cumulative Reward`, `Episode Length`, and `Policy/Entropy`.
4. Evaluate both models in `InferenceOnly` mode (≥100 episodes each) and run `python scripts/compare_results.py` to generate the final comparison table.