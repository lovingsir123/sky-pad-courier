param(
    [ValidateSet("A", "B", "C")]
    [string]$Experiment = "A",
    [string]$UnityExe = "C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe",
    [string]$RunId = "",
    [switch]$SkipBuild,
    [switch]$UseWslTrainer
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot

if ($Experiment -eq "A") {
    $Label = "ObsA_Sparse"
    $Config = "config/obstacles_exp_a.yaml"
    $Proximity = "false"
    $Fall = "-1"
    $Shaping = "0"
} elseif ($Experiment -eq "B") {
    $Label = "ObsB_Shaped"
    $Config = "config/obstacles_exp_b.yaml"
    $Proximity = "true"
    $Fall = "-1"
    $Shaping = "0"
} else {
    $Label = "ObsC_Neutral"
    $Config = "config/obstacles_exp_c_neutral.yaml"
    $Proximity = "false"
    $Fall = "-3"
    $Shaping = "0.05"
}
if ([string]::IsNullOrWhiteSpace($RunId)) { $RunId = $Label }

function Invoke-UnityMethod {
    param([string]$Method, [string]$LogFile, [string[]]$ExtraArgs = @())
    $arguments = @("-batchmode", "-quit", "-projectPath", $Root, "-executeMethod", $Method, "-logFile", $LogFile) + $ExtraArgs
    & $UnityExe @arguments
    if ($LASTEXITCODE -ne 0) { throw "Unity method $Method failed with exit code $LASTEXITCODE" }
}

Set-Location -LiteralPath $Root
Write-Host "[SkyPadObs] Configuring $Label (proximity=$Proximity)"
Invoke-UnityMethod -Method "SkyPadObstacleBuilder.ConfigureObstaclesFromCli" -LogFile "Logs/unity_obs_config_$Label.log" -ExtraArgs @(
    "-runLabel", $Label, "-obstacleCount", "3", "-stepPenalty", "-0.001",
    "-fallPenalty", $Fall, "-progressShaping", $Shaping,
    "-proximityPenalty", $Proximity, "-staticObstacles", "false",
    "-maxStep", "600", "-decisionPeriod", "5", "-singleArea", "false", "-behaviorType", "Default"
)

if (-not $SkipBuild) {
    Write-Host "[SkyPadObs] Building obstacles trainer executable"
    Invoke-UnityMethod -Method "SkyPadObstacleBuilder.BuildObstaclesTrainerExecutable" -LogFile "Logs/unity_obs_build_trainer.log"
}

$Start = Get-Date
if ($UseWslTrainer) {
    $WslRoot = (& wsl.exe wslpath -a $Root).Trim()
    $Cmd = "source '$WslRoot/Docs/.agent-cache/miniconda3/etc/profile.d/conda.sh' && conda activate mlagents && cd '$WslRoot' && ln -sf SkyPadObstaclesTrainer.exe Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.x86_64 && mlagents-learn '$Config' --env='./Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.x86_64' --run-id='$RunId' --results-dir='results' --force --no-graphics"
    & wsl.exe bash -lc $Cmd
} else {
    & mlagents-learn $Config "--env=./Builds/SkyPadObstaclesTrainer/SkyPadObstaclesTrainer.exe" "--run-id=$RunId" "--results-dir=results" --force --no-graphics
}
if ($LASTEXITCODE -ne 0) { throw "mlagents-learn failed with exit code $LASTEXITCODE" }
$Duration = [int]((Get-Date) - $Start).TotalSeconds

$Onnx = Get-ChildItem -Path (Join-Path $Root "results/$RunId") -Recurse -Filter "MoveToTargetObstacles.onnx" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $Onnx) {
    $Onnx = Get-ChildItem -Path (Join-Path $Root "results/$RunId") -Recurse -Filter "*.onnx" -ErrorAction SilentlyContinue | Select-Object -First 1
}
if (-not $Onnx) { throw "ONNX model not found under results/$RunId" }
$ModelsDir = Join-Path $Root "Assets/Models"
New-Item -ItemType Directory -Force -Path $ModelsDir | Out-Null
Copy-Item -Force $Onnx.FullName (Join-Path $ModelsDir "$Label.onnx")
if ($Label -eq "ObsC_Neutral") {
    $TempModel = Join-Path $ModelsDir "$Label.sym.tmp.onnx"
    & python "scripts/symmetrize_obstacles_policy_onnx.py" (Join-Path $ModelsDir "$Label.onnx") $TempModel
    if ($LASTEXITCODE -ne 0) { throw "symmetrize_obstacles_policy_onnx.py failed" }
    Move-Item -Force $TempModel (Join-Path $ModelsDir "$Label.onnx")
    Write-Host "[SkyPadObs] Applied D4 symmetry to $Label"
}
Write-Host "[SkyPadObs] Copied ONNX -> Assets/Models/$Label.onnx"
New-Item -ItemType Directory -Force -Path (Join-Path $Root "Logs") | Out-Null
$DurationLine = "{0}`t{1}`t{2}`t{3}s" -f (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"), $Label, $RunId, $Duration
Add-Content -Path (Join-Path $Root "Logs/obstacles_training_durations.txt") -Value $DurationLine
Write-Host "[SkyPadObs] Training duration: ${Duration}s"
