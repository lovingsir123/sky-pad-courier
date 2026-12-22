# Sky-Pad Courier Runbook

Project: `GC14_MLAgents_MoveToTarget_PPO`  
Unity: `6000.7.1f1` (Windows) · ML-Agents `4.2.0` · WSL Python `3.10.12`, `mlagents==1.1.0` · optional CUDA torch `2.1.2+cu121`

## Layout

- `Assets/Scripts/Obstacles/` — isolated v2 hazard obstacle runtime scripts.
- `Assets/Scripts/Core/` — `EpisodeOutcome`, `MoveToTargetAgent`, `EpisodeMetricsLogger`.
- `Assets/Scripts/Visuals/` — `SkyPadFeedbackController`, `SkyPadHudController`.
- `Assets/Scripts/Editor/` — `SkyPadProjectBuilder`, `SkyPadSceneValidator`.
- `Assets/Scenes/MLAgents_MoveToTarget.unity` — generated arena scene.
- `Assets/Models/` — trained `ExpA_Baseline.onnx` / `ExpB_Modified.onnx` / optional `ExpC_Neutral.onnx`, plus obstacle models `ObsA_Sparse.onnx` / `ObsB_Shaped.onnx` / `ObsC_Neutral.onnx`.
- `config/` — PPO YAMLs for Training A, B and optional C.
- `scripts/` — training wrappers, comparison, direction probe and ONNX symmetrizer.
- `Docs/.agent-cache/` — ignored agent/tool cache and WSL Python environment.

## RL Contract

- Behavior: `MoveToTarget`
- Observations: 5 (`dir.x`, `dir.z`, normalized distance, `linearVelocity.x`, `linearVelocity.z`)
- Actions: 2 continuous (`moveX`, `moveZ`, `[-1, 1]`)
- Reward: `+1.0` target, `-1.0` fall, `-0.001` baseline step penalty (`-0.005` modified)
- Max Step: `500`, Decision Period: `5`, `TakeActionsBetweenDecisions = true`

## Build & Configure Scene (Windows Unity CLI via PowerShell)

Run from the project root. Close any Editor holding the project lock first.

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe"
$project = (Get-Location).Path

& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadProjectBuilder.BuildBaselineScene `
  -logFile Logs/unity_build_scene.log

& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadProjectBuilder.ConfigureExperimentFromCli `
  -runLabel ExpA_Baseline -stepPenalty -0.001 -decisionPeriod 5 -maxStep 500 `
  -behaviorType Default -logFile Logs/unity_config_expA.log
```

Supported `ConfigureExperimentFromCli` flags: `-runLabel`, `-stepPenalty`, `-fallPenalty`, `-progressShaping`, `-decisionPeriod`, `-maxStep`, `-behaviorType <Default|HeuristicOnly|InferenceOnly>`, `-modelPath <Assets/Models/...onnx>`. Defaults preserve the GDD contract.

Validate:

```powershell
& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadSceneValidator.ValidateProjectAndScene `
  -logFile Logs/unity_validate.log
```

All checks must print `[PASS]` and the process must exit `0`.

Build standalone trainer:

```powershell
& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadProjectBuilder.BuildTrainerExecutable `
  -logFile Logs/unity_build_trainer.log
```

Output: `Builds/SkyPadTrainer/SkyPadTrainer.exe`.

## WSL Python Trainer Setup

The trainer environment lives in `Docs/.agent-cache/miniconda3` (ignored). It uses Python `3.10.12`, `mlagents==1.1.0`, and `tensorboard`:

```bash
source Docs/.agent-cache/miniconda3/etc/profile.d/conda.sh
conda activate mlagents
mlagents-learn --help
```

Optional NVIDIA CUDA (RTX 4060 verified in this workspace):

```bash
pip install --force-reinstall torch==2.1.2+cu121 --index-url https://download.pytorch.org/whl/cu121
python -c "import torch; print(torch.__version__, torch.cuda.is_available(), torch.cuda.get_device_name(0))"
# Expected: 2.1.2+cu121 True NVIDIA GeForce RTX 4060 Laptop GPU
```

`run_training.sh` configures the scene, builds the trainer executable, runs `mlagents-learn`, copies the ONNX model to `Assets/Models/`, and logs wall-clock time to `Logs/training_durations.txt`.

```bash
# Training A (baseline, step penalty -0.001)
./scripts/run_training.sh A

# Training B (modified, step penalty -0.005)
./scripts/run_training.sh B

# Optional neutral gameplay model (GPU, fall penalty -3, symmetric progress shaping 0.05)
./scripts/run_training.sh C
```

`scripts/run_training.ps1` is the PowerShell equivalent (`-UseWslTrainer` invokes the WSL conda env).

## Smoke Test

```bash
source Docs/.agent-cache/miniconda3/etc/profile.d/conda.sh
conda activate mlagents
ln -sf SkyPadTrainer.exe Builds/SkyPadTrainer/SkyPadTrainer.x86_64
mlagents-learn config/smoke_test.yaml \
  --env="./Builds/SkyPadTrainer/SkyPadTrainer.x86_64" \
  --run-id=SmokeTest --results-dir=results --force --no-graphics
```

Require gRPC connection, 5 observations, no `NaN`, proper resets, and `results/SmokeTest/.../MoveToTarget.onnx` (the wrapper scripts search recursively for the ONNX).

## Inference Evaluation

1. Configure `InferenceOnly` with the model and save the scene.
2. Build the player (`BuildTrainerExecutable`).
3. Run the player headless from the project root with `-evalEpisodes 100`; `EpisodeMetricsLogger` writes `Logs/eval_{label}_{mode}.csv` and exits after 100 episodes.

Example configure command:

```powershell
& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadProjectBuilder.ConfigureExperimentFromCli `
  -runLabel ExpA_Baseline -stepPenalty -0.001 -decisionPeriod 5 -maxStep 500 `
  -behaviorType InferenceOnly -modelPath Assets/Models/ExpA_Baseline.onnx `
  -logFile Logs/unity_config_inference_A.log
```

Run the built player headless:

```powershell
& "Builds\SkyPadTrainer\SkyPadTrainer.exe" -batchmode -nographics -logFile Logs\inference_expA.log -evalEpisodes 100
```

Repeat for `ExpB_Modified` with `Assets/Models/ExpB_Modified.onnx` and `-runLabel ExpB_Modified -stepPenalty -0.005`. Restore the baseline `Default` configuration afterward if needed.

## Comparison & TensorBoard

```bash
python scripts/compare_results.py
tensorboard --logdir results --port 6006
```

`compare_results.py` reads `Logs/eval_ExpA_Baseline_*.csv` and `Logs/eval_ExpB_Modified_*.csv`, prints the Markdown table, and adds latest TensorBoard scalars when event files are available.

## Optional Neutral Gameplay Model (ExpC)

`ExpC_Neutral` is outside the required A/B reward contract. It keeps the same 5 observations, 2 continuous actions, `MaxStep=500`, `DecisionPeriod=5`, `TakeActionsBetweenDecisions=true`, parent reward `+1.0` target and `-0.001` step penalty, with `-3.0` fall penalty and symmetric distance-progress shaping `+0.05`. `config/exp_c_neutral.yaml` sets `torch_settings.device: cuda` and 1,000,000 steps.

`run_training.sh C` copies results to `Assets/Models/ExpC_Neutral.onnx` after applying `scripts/symmetrize_policy_onnx.py`, which averages the deterministic policy over the 8 D4 rotations/reflections to remove directional bias. Verify symmetry and directional alignment:

```bash
python scripts/probe_direction_bias.py Assets/Models/ExpC_Neutral.onnx
# Requires min_dot > 0.3 and mean_action_norm < 0.05 (PASS).
```

Raw trained ONNX remains in `results/ExpC_Neutral/MoveToTarget.onnx`; the symmetrized asset is in `Assets/Models/ExpC_Neutral.onnx`.

## v2 Hazard Obstacles Expansion (Isolated)

Spec: `Docs/gdd_tdd_sky_pad_courier_v2_obstacle_avoidance.md`. Does not modify `Assets/Scenes/MLAgents_MoveToTarget.unity` or `MoveToTarget`.

- Scene: `Assets/Scenes/MLAgents_SkyPad_Obstacles.unity` (3x3 grid, 9 arenas, spacing 18).
- Prefab: `Assets/Prefabs/SkyPadObstacleArea.prefab`.
- Behavior: `MoveToTargetObstacles`; 7 vector observations + 13-ray `RayPerceptionSensorComponent3D` (2 detectable tags -> 52 floats); 2 continuous actions; `MaxStep=600`; `DecisionPeriod=5`; `TakeActionsBetweenDecisions=true`.
- Reward: `+1.0` target, `-1.0` obstacle hit, `-1.0` fall, `-0.001` step; optional `ObsB_Shaped` proximity penalty `-0.002`/step when surface gap `< 0.55`.
- Optional `ObsC_Neutral`: fall `-3.0`, symmetric distance progress shaping `+0.05`, obstacle `-1.0`, step `-0.001`; D4 action averaging removes directional drift. A/B reward defaults are unchanged.
- Scripts: `Assets/Scripts/Obstacles/`; editor builder/validator: `SkyPadObstacleBuilder`, `SkyPadObstacleValidator`.
- Agent collider uses `Assets/Materials/SkyPadAgentFrictionless.physicMaterial` (friction 0, Minimum combine) so horizontal `AddForce` movement is not cancelled by ground friction.

Build scene and configure `ObsA_Sparse`:

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe"
$project = (Get-Location).Path

& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadObstacleBuilder.BuildObstaclesScene `
  -logFile Logs/unity_obs_build.log

& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadObstacleBuilder.ConfigureObstaclesFromCli `
  -runLabel ObsA_Sparse -obstacleCount 3 -stepPenalty -0.001 `
  -proximityPenalty false -staticObstacles false -maxStep 600 -decisionPeriod 5 `
  -singleArea false -behaviorType Default -logFile Logs/unity_obs_configA.log

& $unity -batchmode -quit -projectPath $project `
  -executeMethod SkyPadObstacleValidator.ValidateObstaclesScene `
  -logFile Logs/unity_obs_validate.log
```

Train/smoke/eval:

```bash
./scripts/run_obstacles_training.sh A   # ObsA_Sparse, 1M steps
./scripts/run_obstacles_training.sh B   # optional ObsB_Shaped, 1M steps
./scripts/run_obstacles_training.sh C   # optional ObsC_Neutral, 1M GPU steps + D4 symmetrize
python scripts/compare_obstacles.py
```

Smoke test uses `config/obstacles_exp_a.yaml` for 10,000 steps with WSL symlink `Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.x86_64 -> SkyPadObstaclesTrainer.exe`; expect `results/ObsSmoke/MoveToTargetObstacles.onnx`. Inference eval: configure `-singleArea true -behaviorType InferenceOnly -modelPath Assets/Models/ObsA_Sparse.onnx`, build `SkyPadObstacleBuilder.BuildObstaclesTrainerExecutable`, run `Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.exe -batchmode -nographics -evalEpisodes 100 -logFile Logs/inference_obsA.log`. CSV logs: `Logs/obs_eval_{label}_{mode}.csv`. Manual WASD: configure `-singleArea true -behaviorType HeuristicOnly`, play scene in Editor.

Observed InferenceOnly results (100 episodes each, `-singleArea true`, headless): `ObsA_Sparse` 91% success / 3% obstacle hit / 0% fall / 6% timeout, avg success steps 96.25, avg min clearance 0.835, avg reward 0.7466; `ObsB_Shaped` 94% success / 3% obstacle hit / 0% fall / 3% timeout, avg success steps 83.41, avg min clearance 0.921, avg reward 0.8064; `ObsC_Neutral` 86% success / 14% obstacle hit / 0% fall / 0% timeout, avg success steps 85.60, avg min clearance 0.555, avg reward 0.8303. Saved table: `results/obstacles_comparison_table.md`.

Neutral obstacle policy verification:

```bash
python scripts/probe_obstacles_direction_bias.py Assets/Models/ObsA_Sparse.onnx Assets/Models/ObsB_Shaped.onnx Assets/Models/ObsC_Neutral.onnx
python scripts/symmetrize_obstacles_policy_onnx.py results/ObsC_Neutral/MoveToTargetObstacles.onnx Assets/Models/ObsC_Neutral.onnx
```

`ObsC_Neutral` probe: `min_dot=0.376`, `mean_action_norm=0.000` PASS. Raw C policy fails (`mean_action_norm=0.464`), so D4 averaging is required for neutral behavior. Probe and raw output are kept in `results/ObsC_Neutral/`.

## Heuristic Mode (WASD)

Configure `-behaviorType HeuristicOnly` (same command shape as above), open the scene in Unity Play mode, and use WASD or Arrow keys. `Active Input Handling` is set to `Both` (`activeInputHandler: 2`), so `Input.GetAxisRaw("Horizontal"/"Vertical")` works with the legacy Input Manager. The HUD is skipped in batchmode and shown in Play mode.

Manual checks: move with WASD/arrows, hit green Energy Beacon (success flash + reset), fall off the pad (red flash + reset), and confirm the HUD counters update.
