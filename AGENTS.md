# Sky-Pad Courier Execution Plan

Goal: build `GC14_MLAgents_MoveToTarget_PPO` (Sky-Pad Courier) code-first, then run headless Unity CLI scene assembly and final validation/training.

## Guardrails (anti-rabbit-hole)

- Exit predicate: Unity batchmode compile exits `0`; `SkyPadSceneValidator.ValidateProjectAndScene` prints only `[PASS]` and exits `0`; smoke test produces `results/SmokeTest/MoveToTarget.onnx`; full A/B training completes; inference evaluation logs >=100 episodes per model; `compare_results.py` prints the comparison table.
- Budgets: `M_max=3` failed mutate→verify cycles per error, `R_max=2` non-converging cycles, `D_max=8` discovery calls per unknown, `X_max=2` failed external attempts per dependency/resource.
- On any cap: stop, preserve workspace, emit `[GUARD YIELD]` report, await user.
- Code-first: Phases 1–4 complete before any debugging/compile-error fixing. Phase 5 builds scene. Phase 6 is the only debugging/validation phase.
- Mandatory RL contract: behavior `MoveToTarget`; 5 vector observations; 2 continuous actions; reward `+1.0` / `-1.0` / `-0.001` baseline; `MaxStep=500`; `DecisionPeriod=5`; `TakeActionsBetweenDecisions=true`.
- Optional extensions (`MLAgents_SkyPad_V2`, obstacles, moving target) and ThirdParty downloads are out of scope. Use primitive fallbacks.
- Agent cache/scratch/tool env lives only in `Docs/.agent-cache/` and is gitignored.

## Environment

- WSL: repo at `/mnt/c/Users/lovin/Projects/Unity/sky-pad-courier`; cache under `Docs/.agent-cache/`.
- Windows: Unity `6000.7.1f1` at `C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe`; invoke Unity CLI / batchmode from WSL through `powershell.exe`.
- Python/trainer: install Python `3.10.12` + `mlagents==1.1.0` + `tensorboard` in WSL under `Docs/.agent-cache/`.
- Unity Editor must not hold the project lock during batchmode. Save any existing unsaved scene if possible before closing the Editor; never discard user work silently.

## Phase 0 — Plan & repo baseline

- [x] Write `AGENTS.md`.
- [x] Update `.gitignore`: stop ignoring `.gitignore` and `/Docs/`; add `Docs/.agent-cache/`.
- [x] Make baseline git commit (existing Unity scaffold + GDD + plan + ignore rules).
- [x] Confirm project has no active Editor lock before batchmode.

## Phase 1 — Scaffolding & dependency inspection

- [x] Create directory layout from GDD §2.2.
- [x] Add `com.unity.ml-agents` 4.x to `Packages/manifest.json` and resolve through Unity.
- [x] Inspect installed package headers in `Library/PackageCache/com.unity.ml-agents@*/`:
  - `Runtime/Policies/BehaviorParameters.cs`
  - `ActionSpec.cs`
  - `Agent.cs`
  - `DecisionRequester.cs`
  - model/inference asset type (`ModelAsset` vs `NNModel`) and namespace.
- [x] Set `activeInputHandler: 2` (Both) in `ProjectSettings/ProjectSettings.asset`.
- [x] Commit Phase 1.

## Phase 2 — Runtime C# (write all before debugging)

- [x] `Assets/Scripts/Core/EpisodeOutcome.cs`
- [x] `Assets/Scripts/Core/MoveToTargetAgent.cs`
- [x] `Assets/Scripts/Core/EpisodeMetricsLogger.cs` (CSV `Logs/eval_{label}_{mode}.csv`, buffered flush every 10 episodes + on destroy/quit, `-evalEpisodes N` auto-quit helper)
- [x] `Assets/Scripts/Visuals/SkyPadFeedbackController.cs` (MPB flash, trail clear, audio gate for `Time.timeScale > 1.5f` or `Application.isBatchMode`)
- [x] `Assets/Scripts/Visuals/SkyPadHudController.cs` (legacy `UnityEngine.UI.Text`, skipped in batchmode)
- [x] Commit Phase 2.

## Phase 3 — Editor automation (write all before debugging)

- [x] `Assets/Scripts/Editor/SkyPadProjectBuilder.cs`
  - `BuildBaselineScene()`: Target tag, scene hierarchy (`TrainingArea`, `Ground`, non-collider border strips, `Agent` + collider-free `Visual` + `TrailRenderer` + 2 `AudioSource`, `Target` trigger + tag + collider-free `Visual` + beam), camera/light/HUD, ML-Agents components, primitive fallback, optional ThirdParty keyword binding, save scene + build settings.
  - `ConfigureExperimentFromCli()`: parse `-runLabel`, `-stepPenalty`, `-decisionPeriod`, `-maxStep`, `-behaviorType`, `-modelPath`; apply + bind model using installed inference type; save scene.
  - `BuildTrainerExecutable()`: `Builds/SkyPadTrainer/SkyPadTrainer.exe`.
- [x] `Assets/Scripts/Editor/SkyPadSceneValidator.cs`: `ValidateProjectAndScene()`, print `[PASS]`/`[FAIL]`, batchmode exit `1` on failure. Checks GDD §2.4.G.
- [x] Commit Phase 3.

## Phase 4 — Configs, scripts, docs (write all before debugging)

- [x] `config/exp_a_baseline.yaml` and `config/exp_b_modified.yaml` (GDD §2.5).
- [x] `scripts/run_training.ps1` and `scripts/run_training.sh`.
- [x] `scripts/compare_results.py` (CSV + optional TensorBoard event parsing, Markdown table).
- [x] `CREDITS.md` and `README_RUNBOOK.md`.
- [x] Commit Phase 4.

## Phase 5 — Headless scene assembly (Unity CLI via PowerShell)

- [x] Run `BuildBaselineScene` batchmode; log to `Logs/unity_build_scene.log`.
- [x] Run `ConfigureExperimentFromCli` baseline (`ExpA_Baseline`, `-0.001`, period `5`, max step `500`, `Default`); log to `Logs/unity_config_expA.log`.
- [x] Commit generated scene/materials/meta.

## Phase 6 — Final debugging, validation, training

### 6.1 Compile audit
- [x] Inspect logs for `error CS`, exceptions, obsolete API; use `-stackTraceLogType Full` if needed. Resolve within guard budgets.

### 6.2 Scene validation
- [x] Run `ValidateProjectAndScene` batchmode; require all `[PASS]`, exit `0`.

### 6.3 WSL Python environment + smoke
- [x] Provision/verify WSL conda env under `Docs/.agent-cache/`: Python `3.10.12`, `mlagents==1.1.0`, `tensorboard`; verify `mlagents-learn --help`.
- [x] Build trainer executable via `BuildTrainerExecutable`.
- [x] Run 5000-step smoke test; require gRPC connect, obs size 5, no NaN, resets, generated ONNX.
- [x] Handle WSL↔Windows networking within `X_max=2`; otherwise guard yield.
  - Attempt 1: `--env=...SkyPadTrainer.exe` failed (Linux `mlagents_envs` path validation strips `.exe` and rejects).
  - Attempt 2: symlink `SkyPadTrainer.x86_64 -> SkyPadTrainer.exe` (WSLInterop binfmt) connected gRPC, trained 5000 steps, exported `results/SmokeTest/MoveToTarget.onnx`; no NaN/obs errors. Also pinned `setuptools<81` for `pkg_resources`.

### 6.4 Full training A/B + evaluation
- [x] Train `ExpA_Baseline` 500,000 steps; copy ONNX to `Assets/Models/ExpA_Baseline.onnx`; log wall time.
- [x] Reconfigure + train `ExpB_Modified` 500,000 steps; copy ONNX to `Assets/Models/ExpB_Modified.onnx`; log wall time.
- [x] Verify TensorBoard event files in `results/`.
- [x] Evaluate both models in `InferenceOnly` mode >=100 episodes each (standalone headless player); require CSV logs.
- [x] Run `compare_results.py`; print/save comparison table.
- [x] Verify `HeuristicOnly` configuration + validator; document manual WASD check.
- [x] Restore baseline scene config, commit final models/scene/fixes.

## Phase 7 — Optional GPU Neutral Model (post-GDD)

- [x] Install CUDA torch `2.1.2+cu121` in WSL env; verify RTX 4060 CUDA available.
- [x] Add optional fall-penalty + progress-shaping CLI/config support (defaults preserve GDD A/B contract).
- [x] Train `ExpC_Neutral` 1,000,000 steps on GPU (`config/exp_c_neutral.yaml`); keep A/B artifacts unchanged.
- [x] Add `scripts/probe_direction_bias.py` + `scripts/symmetrize_policy_onnx.py`; symmetrize C deterministic output with D4 averaging.
- [x] Evaluate C `InferenceOnly` 100 episodes; probe PASS; restore baseline scene + validator PASS.

## Phase 8 — v2 Hazard Obstacles Expansion (isolated)

Spec: `Docs/gdd_tdd_sky_pad_courier_v2_obstacle_avoidance.md`.
Isolation: do not modify `Assets/Scenes/MLAgents_MoveToTarget.unity` or `MoveToTarget` behavior; all new code/assets stay in isolated paths; behavior `MoveToTargetObstacles`.

- [x] Phase 1: inspect existing scripts, manifest, TagManager, ML-Agents `RayPerceptionSensorComponent3D` / `BehaviorParameters`.
- [x] Phase 2: write obstacle runtime scripts in `Assets/Scripts/Obstacles/` (`ObstacleEpisodeOutcome`, `ObstacleArenaSpawner`, `MoveToTargetObstacleAgent`, `ObstacleMetricsLogger`, `ObstacleFeedbackController`, `ObstacleHudController`).
- [x] Phase 3: write `SkyPadObstacleBuilder` and `SkyPadObstacleValidator` in `Assets/Scripts/Editor/`.
- [x] Phase 4: write `config/obstacles_exp_a.yaml`, `config/obstacles_exp_b.yaml`, `scripts/run_obstacles_training.{sh,ps1}`, `scripts/compare_obstacles.py`, docs.
- [x] Phase 5: headless `BuildObstaclesScene`, configure `ObsA_Sparse` (9 arenas, `Default`), build `Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.exe`.
- [x] Phase 6.1: audit build logs for compile errors/exceptions/obsolete APIs.
- [x] Phase 6.2: `SkyPadObstacleValidator.ValidateObstaclesScene` all `[PASS]`, exit `0`; baseline validator still `[PASS]`.
- [x] Phase 6.3: 10,000-step `ObsSmoke` PPO test; obs `7 + 52`, no NaN, no CSV lock, `results/ObsSmoke/MoveToTargetObstacles.onnx`.
- [x] Phase 6.4: train `ObsA_Sparse` 1,000,000 steps; copy `Assets/Models/ObsA_Sparse.onnx`; TensorBoard events present.
- [x] Phase 6.5: optional train `ObsB_Shaped` 1,000,000 steps; copy `Assets/Models/ObsB_Shaped.onnx`.
- [x] Phase 6.6: evaluate models `InferenceOnly`, `-singleArea true`, 100 episodes each; `compare_obstacles.py` comparison table.
- [x] Phase 6.7: verify `HeuristicOnly` config/validator; restore obstacle scene defaults; baseline scene untouched; commit.
- [x] Phase 6.8: optional `ObsC_Neutral` (fall `-3`, shaping `+0.05`, GPU 1M), D4 obstacle-policy symmetrizer, direction-bias probe, 100-episode eval; keep A/B unchanged.

## Progress Log

- 2026-12-21: Plan written; execution starting.

- 2026-12-21: Smoke test passed (`results/SmokeTest/MoveToTarget.onnx`, 5000 steps, 16s). WSL launch uses `SkyPadTrainer.x86_64 -> SkyPadTrainer.exe` symlink; `setuptools<81` pinned for `pkg_resources`.
- 2026-12-21: Training A completed: 500,000 steps, 1179s; `Assets/Models/ExpA_Baseline.onnx`; train CSV 5462 episodes, 464 success, 176 fall.
- 2026-12-21: Training B completed: 500,000 steps, 1245s; `Assets/Models/ExpB_Modified.onnx`; train CSV 21551 episodes, 10137 success, 9954 fall (reward hacking cliff dives, as expected from GDD).
- 2026-12-21: TensorBoard events present for SmokeTest, ExpA, ExpB in `results/`.
- 2026-12-21: InferenceOnly eval (100 episodes each, headless standalone): A success 26%, fall 5%, timeout 69%, avg success steps 143.12, avg reward -0.1818; B success 62%, fall 38%, timeout 0%, avg success steps 63.94, avg reward -0.1408. Saved `results/comparison_table.md`.
- 2026-12-21: HeuristicOnly configured + validator PASS; manual Play-mode WASD check documented in `README_RUNBOOK.md` (requires interactive Editor).
- 2026-12-21: Baseline scene restored (ExpA_Baseline, Default, stepPenalty -0.001, no model); validator PASS (0 failures).
- 2026-12-21: Manual Editor Play-mode test logged 10 Default-mode episodes (9 success, 1 timeout, 0 fall); no errors in `Editor.log`. `compare_results.py` now excludes `*_Default.csv` playtest logs; comparison output unchanged.
- 2026-12-21: Optional ExpC_Neutral added: CUDA torch `2.1.2+cu121` verified on RTX 4060 Laptop GPU; 1,000,000 PPO steps on GPU in 3879s; reward +1 target / -3 fall / -0.001 step / +0.05 symmetric distance progress shaping. Raw train CSV: 56,660 episodes, 53,835 success, 297 fall, 2528 timeout. Raw policy probe showed saturating diagonal bias; D4 rotation/reflection averaging (`scripts/symmetrize_policy_onnx.py`) makes probe PASS (`min_dot=1.000`, `mean_action_norm=0.000`). InferenceOnly eval 100 episodes: 100% success, 0% fall, 0% timeout, avg success steps 64.2, avg reward 1.0956. Saved `results/ExpC_Neutral/direction_probe.txt` and `results/eval_ExpC_Neutral_InferenceOnly.csv`. A/B comparison artifacts unchanged. Baseline scene restored (`ExpA_Baseline`, `Default`, fall -1, shaping 0, no model); validator PASS (0 failures).

- 2026-12-22: v2 obstacle expansion complete. Fixed first ObsA run (constant -0.6, all timeout): agent box collider stuck on high-friction ground. Added `Assets/Materials/SkyPadAgentFrictionless.physicMaterial` (friction 0, combine Minimum) assigned by `SkyPadObstacleBuilder`. Retrained ObsA_Sparse 1,000,000 steps (1245s, reward 0.826; train CSV 36,653 episodes: 32,195 success, 2,753 obstacle hit, 997 timeout, 708 fall). Trained ObsB_Shaped 1,000,000 steps (1069s, reward 0.811; train CSV 37,327 episodes: 33,310 success, 2,337 obstacle hit, 938 timeout, 742 fall). InferenceOnly 100 episodes each: A 91% success / 3% obstacle hit / 0% fall / 6% timeout, avg success steps 96.25, avg min clearance 0.835, avg reward 0.7466; B 94% success / 2% obstacle hit / 0% fall / 4% timeout, avg success steps 102.76, avg min clearance 0.836, avg reward 0.7879. Saved `results/obstacles_comparison_table.md`; TensorBoard events under `results/ObsA_Sparse/` and `results/ObsB_Shaped/`. HeuristicOnly config + obstacle validator PASS; restored v2 defaults (9 arenas, ObsA_Sparse, Default, no model) and baseline validator PASS; baseline scene untouched.

- 2026-12-22: Optional `ObsC_Neutral` obstacle policy added. Added `-fallPenalty`/`-progressShaping` support (defaults preserve A/B), `config/obstacles_exp_c_neutral.yaml`, C support in run/compare scripts, `scripts/probe_obstacles_direction_bias.py`, `scripts/symmetrize_obstacles_policy_onnx.py`. Trained 1M GPU steps (1112s, train reward 0.979; train CSV 37,883 episodes: 32,553 success, 4,172 obstacle hit, 734 timeout, 424 fall). Raw C policy probe failed (`min_dot=-0.155`, `mean_action_norm=0.464`); D4 symmetrized output passes (`min_dot=0.376`, `mean_action_norm=0.000`). InferenceOnly 100 episodes: 86% success, 14% obstacle hit, 0% fall, 0% timeout, avg success steps 85.60, avg reward 0.8303. Saved `Assets/Models/ObsC_Neutral.onnx`, `results/ObsC_Neutral/direction_probe.txt`, `results/obstacles_comparison_table.md`; A/B artifacts unchanged. Current scene configured `ObsC_Neutral` InferenceOnly, `singleArea true`, center arena at origin, camera `(0,15,-12)`.

