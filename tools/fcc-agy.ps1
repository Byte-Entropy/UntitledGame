param(
    [string]$Task = "",
    [string]$SpecFile = "",
    [string[]]$Files = @(),
    [ValidateSet("auto", "fcc", "agy")]
    [string]$Backend = "auto",
    [string]$Model = "",
    [ValidateSet("none", "low", "medium", "high")]
    [string]$Effort = "low",
    [switch]$VerifyBuild,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot

if (-not [string]::IsNullOrWhiteSpace($SpecFile)) {
    if (-not (Test-Path $SpecFile)) {
        Write-Error "SpecFile not found: $SpecFile"
        exit 1
    }
    $Task = Get-Content -Raw -Path $SpecFile
}

if ([string]::IsNullOrWhiteSpace($Task)) {
    Write-Host "Usage: .\fcc-agy.cmd -Task '<concise spec>' [-Files 'path1','path2'] [-Backend auto|fcc|agy] [-Effort low|medium] [-VerifyBuild]"
    exit 1
}

function Resolve-Backend([string]$requested) {
    $hasFcc = $null -ne (Get-Command "fcc" -ErrorAction SilentlyContinue)
    $hasClaude = $null -ne (Get-Command "claude" -ErrorAction SilentlyContinue)
    $hasAgy = $null -ne (Get-Command "agy" -ErrorAction SilentlyContinue)

    if ($requested -eq "fcc") {
        if ($hasFcc) { return "fcc" }
        if ($hasClaude) { return "claude" }
        throw "FCC backend requested, but neither 'fcc' nor 'claude' is on PATH. Install Free Claude Code or use -Backend agy."
    }
    if ($requested -eq "agy") {
        if ($hasAgy) { return "agy" }
        throw "AGY backend requested, but 'agy' CLI is not on PATH."
    }
    if ($hasFcc) { return "fcc" }
    if ($hasClaude) { return "claude" }
    if ($hasAgy) { return "agy" }
    throw "No supported CLI found on PATH (checked: fcc, claude, agy)."
}

$resolved = Resolve-Backend $Backend

$expandedFiles = @()
foreach ($f in $Files) {
    foreach ($part in ($f -split ',')) {
        $trimmed = $part.Trim()
        if ($trimmed.Length -gt 0) { $expandedFiles += $trimmed }
    }
}

$fileHint = ""
if ($expandedFiles.Count -gt 0) {
    $fileHint = "TARGET FILES (scope edits here only): " + ($expandedFiles -join ", ") + "`n"
}

$compactPrompt = @"
PROJECT: Craftory (Godot 4.7.2 C# / .NET 8.0) at $repoRoot
RULES: No comments (// or ///) in .cs/.gdshader. Keep edits minimal and strictly scoped. Do not read unrelated files. Do NOT run terminal/build commands (the harness runs dotnet build automatically).
$fileHint
TASK:
$Task

OUTPUT: Return at most 5 concise bullets listing changed files and symbols.
"@

Write-Host "[fcc-agy] backend=$resolved | effort=$Effort | files=$($expandedFiles.Count)" -ForegroundColor Cyan

if ($DryRun) {
    Write-Host "[fcc-agy] DRY RUN prompt:" -ForegroundColor Yellow
    Write-Host $compactPrompt
    exit 0
}

Push-Location $repoRoot
try {
    if ($resolved -eq "fcc") {
        $argsList = @("-p", $compactPrompt, "--allowedTools", "Edit,Write,Read,Bash")
        if (-not [string]::IsNullOrWhiteSpace($Model)) { $argsList += @("--model", $Model) }
        & fcc @argsList
    }
    elseif ($resolved -eq "claude") {
        $argsList = @("-p", $compactPrompt, "--allowedTools", "Edit,Write,Read,Bash")
        if (-not [string]::IsNullOrWhiteSpace($Model)) { $argsList += @("--model", $Model) }
        & claude @argsList
    }
    else {
        $argsList = @("-p", $compactPrompt, "--mode", "accept-edits", "--effort", $Effort, "--output-format", "text", "--disable-slash-commands")
        if (-not [string]::IsNullOrWhiteSpace($Model)) { $argsList += @("--model", $Model) }
        & agy @argsList
    }
    $workerExit = $LASTEXITCODE

    Write-Host "`n[fcc-agy] git diff --stat:" -ForegroundColor Cyan
    & git -C $repoRoot diff --stat

    if ($VerifyBuild) {
        Write-Host "`n[fcc-agy] Verifying dotnet build..." -ForegroundColor Cyan
        & dotnet build (Join-Path $repoRoot "craftory\Craftory.csproj") --nologo -v quiet
        if ($LASTEXITCODE -ne 0) {
            Write-Host "[fcc-agy] BUILD FAILED" -ForegroundColor Red
            exit $LASTEXITCODE
        }
        Write-Host "[fcc-agy] BUILD OK" -ForegroundColor Green
    }

    exit $workerExit
}
finally {
    Pop-Location
}
