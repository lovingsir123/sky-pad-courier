#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
EXPERIMENT="${1:-A}"
SKIP_BUILD="${SKIP_BUILD:-0}"

case "$EXPERIMENT" in
  A|a|ExpA_Baseline)
    LABEL="ExpA_Baseline"
    CONFIG="config/exp_a_baseline.yaml"
    PENALTY="-0.001"
    FALL="-1.0"
    SHAPING="0"
    ;;
  B|b|ExpB_Modified)
    LABEL="ExpB_Modified"
    CONFIG="config/exp_b_modified.yaml"
    PENALTY="-0.005"
    FALL="-1.0"
    SHAPING="0"
    ;;
  C|c|ExpC_Neutral)
    LABEL="ExpC_Neutral"
    CONFIG="config/exp_c_neutral.yaml"
    PENALTY="-0.001"
    FALL="-3.0"
    SHAPING="0.05"
    ;;
  *)
    echo "Usage: $0 [A|B|C]" >&2
    exit 2
    ;;
esac

RUN_ID="${RUN_ID:-$LABEL}"
UNITY_EXE_WIN="${UNITY_EXE_WIN:-C:\\Program Files\\Unity\\Hub\\Editor\\6000.7.1f1\\Editor\\Unity.exe}"
PROJECT_WIN="$(wslpath -w "$ROOT")"
CONDA_ROOT="${MLAGENTS_CONDA_ROOT:-$ROOT/Docs/.agent-cache/miniconda3}"
CONDA_ENV="${MLAGENTS_CONDA_ENV:-mlagents}"

run_unity() {
  local method="$1"
  local log_file="$2"
  shift 2
  local extra=""
  local arg escaped
  for arg in "$@"; do
    escaped="${arg//\'/\'\'}"
    extra+="'$escaped',"
  done
  extra="${extra%,}"
  local args="'-batchmode','-quit','-projectPath','$PROJECT_WIN','-executeMethod','$method','-logFile','$log_file'"
  if [ -n "$extra" ]; then
    args="$args,$extra"
  fi
  powershell.exe -NoProfile -Command "\$ErrorActionPreference='Stop'; Set-Location -LiteralPath '$PROJECT_WIN'; \$unity='$UNITY_EXE_WIN'; \$unityArgs=@($args); & \$unity @unityArgs; exit \$LASTEXITCODE"
}

echo "[SkyPad] Configuring $LABEL ($PENALTY)"
run_unity "SkyPadProjectBuilder.ConfigureExperimentFromCli" "Logs/unity_config_${LABEL}.log" \
  "-runLabel" "$LABEL" "-stepPenalty" "$PENALTY" "-fallPenalty" "$FALL" "-progressShaping" "$SHAPING" "-decisionPeriod" "5" "-maxStep" "500" "-behaviorType" "Default"

if [ "$SKIP_BUILD" != "1" ]; then
  echo "[SkyPad] Building trainer executable"
  run_unity "SkyPadProjectBuilder.BuildTrainerExecutable" "Logs/unity_build_trainer.log"
fi

if [ -f "$CONDA_ROOT/etc/profile.d/conda.sh" ]; then
  # shellcheck disable=SC1090
  source "$CONDA_ROOT/etc/profile.d/conda.sh"
  conda activate "$CONDA_ENV"
fi

echo "[SkyPad] Starting mlagents-learn run $RUN_ID"
START_TS="$(date +%s)"
cd "$ROOT"
# Linux/Python mlagents_envs expects a POSIX executable suffix; WSL interop runs the PE via this symlink.
ln -sf SkyPadTrainer.exe Builds/SkyPadTrainer/SkyPadTrainer.x86_64
mlagents-learn "$CONFIG" \
  --env="./Builds/SkyPadTrainer/SkyPadTrainer.x86_64" \
  --run-id="$RUN_ID" \
  --results-dir="results" \
  --force \
  --no-graphics
END_TS="$(date +%s)"
DURATION="$((END_TS - START_TS))"

ONNX="$(find "$ROOT/results/$RUN_ID" -type f -name 'MoveToTarget.onnx' | head -n 1 || true)"
if [ -z "$ONNX" ]; then
  ONNX="$(find "$ROOT/results/$RUN_ID" -type f -name '*.onnx' | head -n 1 || true)"
fi
if [ -z "$ONNX" ]; then
  echo "[SkyPad] ERROR: ONNX model not found under results/$RUN_ID" >&2
  exit 1
fi
mkdir -p "$ROOT/Assets/Models"
if [ "$LABEL" = "ExpC_Neutral" ]; then
  python "$ROOT/scripts/symmetrize_policy_onnx.py" "$ONNX" "$ROOT/Assets/Models/${LABEL}.onnx"
  echo "[SkyPad] Symmetrized ONNX -> Assets/Models/${LABEL}.onnx"
else
  cp "$ONNX" "$ROOT/Assets/Models/${LABEL}.onnx"
  echo "[SkyPad] Copied ONNX -> Assets/Models/${LABEL}.onnx"
fi
mkdir -p "$ROOT/Logs"
printf '%s\t%s\t%s\t%ss\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$LABEL" "$RUN_ID" "$DURATION" >> "$ROOT/Logs/training_durations.txt"
echo "[SkyPad] Training duration: ${DURATION}s"
