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
- [ ] Train `ExpA_Baseline` 500,000 steps; copy ONNX to `Assets/Models/ExpA_Baseline.onnx`; log wall time.
- [ ] Reconfigure + train `ExpB_Modified` 500,000 steps; copy ONNX to `Assets/Models/ExpB_Modified.onnx`; log wall time.
- [ ] Verify TensorBoard event files in `results/`.
- [ ] Evaluate both models in `InferenceOnly` mode >=100 episodes each (standalone headless player); require CSV logs.
- [ ] Run `compare_results.py`; print/save comparison table.
- [ ] Verify `HeuristicOnly` configuration + validator; document manual WASD check.
- [ ] Restore baseline scene config, commit final models/scene/fixes.

## Progress Log

- 2026-12-21: Plan written; execution starting.
