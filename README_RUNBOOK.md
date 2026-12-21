# Sky-Pad Courier Runbook

Project: `GC14_MLAgents_MoveToTarget_PPO`  
Unity: `6000.7.1f1` (Windows) · ML-Agents `4.2.0` · WSL Python `3.10.12`, `mlagents==1.1.0`

## Layout

- `Assets/Scripts/Core/` — `EpisodeOutcome`, `MoveToTargetAgent`, `EpisodeMetricsLogger`.
- `Assets/Scripts/Visuals/` — `SkyPadFeedbackController`, `SkyPadHudController`.
- `Assets/Scripts/Editor/` — `SkyPadProjectBuilder`, `SkyPadSceneValidator`.
- `Assets/Scenes/MLAgents_MoveToTarget.unity` — generated arena scene.
- `Assets/Models/` — trained `ExpA_Baseline.onnx` / `ExpB_Modified.onnx`.
- `config/` — PPO YAMLs for Training A and B.
- `scripts/` — training wrappers and comparison script.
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

Supported `ConfigureExperimentFromCli` flags: `-runLabel`, `-stepPenalty`, `-decisionPeriod`, `-maxStep`, `-behaviorType <Default|HeuristicOnly|InferenceOnly>`, `-modelPath <Assets/Models/...onnx>`.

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

`run_training.sh` configures the scene, builds the trainer executable, runs `mlagents-learn`, copies the ONNX model to `Assets/Models/`, and logs wall-clock time to `Logs/training_durations.txt`.

```bash
# Training A (baseline, step penalty -0.001)
./scripts/run_training.sh A

# Training B (modified, step penalty -0.005)
./scripts/run_training.sh B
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

## Heuristic Mode (WASD)

Configure `-behaviorType HeuristicOnly` (same command shape as above), open the scene in Unity Play mode, and use WASD or Arrow keys. `Active Input Handling` is set to `Both` (`activeInputHandler: 2`), so `Input.GetAxisRaw("Horizontal"/"Vertical")` works with the legacy Input Manager. The HUD is skipped in batchmode and shown in Play mode.

Manual checks: move with WASD/arrows, hit green Energy Beacon (success flash + reset), fall off the pad (red flash + reset), and confirm the HUD counters update.
