#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
EXPERIMENT="${1:-A}"
SKIP_BUILD="${SKIP_BUILD:-0}"

case "$EXPERIMENT" in
  A|a|ObsA_Sparse)
    LABEL="ObsA_Sparse"
    CONFIG="config/obstacles_exp_a.yaml"
    PROXIMITY="false"
    FALL="-1"
    SHAPING="0"
    ;;
  B|b|ObsB_Shaped)
    LABEL="ObsB_Shaped"
    CONFIG="config/obstacles_exp_b.yaml"
    PROXIMITY="true"
    FALL="-1"
    SHAPING="0"
    ;;
  C|c|ObsC_Neutral)
    LABEL="ObsC_Neutral"
    CONFIG="config/obstacles_exp_c_neutral.yaml"
    PROXIMITY="false"
    FALL="-3"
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

echo "[SkyPadObs] Configuring $LABEL (proximity=$PROXIMITY)"
run_unity "SkyPadObstacleBuilder.ConfigureObstaclesFromCli" "Logs/unity_obs_config_${LABEL}.log" \
  "-runLabel" "$LABEL" "-obstacleCount" "3" "-stepPenalty" "-0.001" \
  "-fallPenalty" "$FALL" "-progressShaping" "$SHAPING" \
  "-proximityPenalty" "$PROXIMITY" "-staticObstacles" "false" \
  "-maxStep" "600" "-decisionPeriod" "5" "-singleArea" "false" "-behaviorType" "Default"

if [ "$SKIP_BUILD" != "1" ]; then
  echo "[SkyPadObs] Building obstacles trainer executable"
  run_unity "SkyPadObstacleBuilder.BuildObstaclesTrainerExecutable" "Logs/unity_obs_build_trainer.log"
fi

if [ -f "$CONDA_ROOT/etc/profile.d/conda.sh" ]; then
  # shellcheck disable=SC1090
  source "$CONDA_ROOT/etc/profile.d/conda.sh"
  conda activate "$CONDA_ENV"
fi

echo "[SkyPadObs] Starting mlagents-learn run $RUN_ID"
START_TS="$(date +%s)"
cd "$ROOT"
# Linux/Python mlagents_envs expects a POSIX executable suffix; WSL interop runs the PE via this symlink.
ln -sf SkyPadObstaclesTrainer.exe Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.x86_64
mlagents-learn "$CONFIG" \
  --env="./Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.x86_64" \
  --run-id="$RUN_ID" \
  --results-dir="results" \
  --force \
  --no-graphics
END_TS="$(date +%s)"
DURATION="$((END_TS - START_TS))"

ONNX="$(find "$ROOT/results/$RUN_ID" -type f -name 'MoveToTargetObstacles.onnx' | head -n 1 || true)"
if [ -z "$ONNX" ]; then
  ONNX="$(find "$ROOT/results/$RUN_ID" -type f -name '*.onnx' | head -n 1 || true)"
fi
if [ -z "$ONNX" ]; then
  echo "[SkyPadObs] ERROR: ONNX model not found under results/$RUN_ID" >&2
  exit 1
fi
mkdir -p "$ROOT/Assets/Models"
cp "$ONNX" "$ROOT/Assets/Models/${LABEL}.onnx"
if [ "$LABEL" = "ObsC_Neutral" ]; then
  TEMP_MODEL="$ROOT/Assets/Models/${LABEL}.sym.tmp.onnx"
  (cd "$ROOT" && python scripts/symmetrize_obstacles_policy_onnx.py "Assets/Models/${LABEL}.onnx" "$TEMP_MODEL")
  mv "$TEMP_MODEL" "$ROOT/Assets/Models/${LABEL}.onnx"
  echo "[SkyPadObs] Applied D4 symmetry to ${LABEL}"
fi
echo "[SkyPadObs] Copied ONNX -> Assets/Models/${LABEL}.onnx"
mkdir -p "$ROOT/Logs"
printf '%s\t%s\t%s\t%ss\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$LABEL" "$RUN_ID" "$DURATION" >> "$ROOT/Logs/obstacles_training_durations.txt"
echo "[SkyPadObs] Training duration: ${DURATION}s"
