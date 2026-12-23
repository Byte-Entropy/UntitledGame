param(
    [string]$Task = "",
    [string]$SpecFile = "",
    [string[]]$Files = @(),
    [ValidateSet("fcc", "agy")]
    [string]$Backend = "fcc",
    [string]$Model = "",
    [ValidateSet("none", "low", "medium", "high")]
    [string]$Effort = "low",
    [string]$ProxyUrl = "http://localhost:8082",
    [int]$MaxTurns = 8,
    [int]$CooldownSeconds = 2,
    [switch]$VerifyBuild,
    [switch]$VerboseDiff,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$repoRoot = (Get-Location).Path

if (-not [string]::IsNullOrWhiteSpace($SpecFile)) {
    if (-not (Test-Path $SpecFile)) {
        Write-Host "[fcc-agy] ERROR: SpecFile not found: $SpecFile" -ForegroundColor Red
        exit 1
    }
    $Task = Get-Content -Raw -Path $SpecFile
}

if ([string]::IsNullOrWhiteSpace($Task)) {
    Write-Host "Usage: .\fcc-agy.cmd -Task '<concise spec>' [-Files 'path1','path2'] [-Backend fcc|agy] [-MaxTurns 8] [-VerifyBuild]" -ForegroundColor Yellow
    exit 1
}

function Find-Exe([string]$name, [string[]]$fallbacks) {
    $cmd = Get-Command $name -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { return $cmd.Source }
    foreach ($p in $fallbacks) {
        if ($p -and (Test-Path $p)) { return $p }
    }
    return $null
}

function Resolve-Backend([string]$requested) {
    $fccClaudePath = Find-Exe "fcc-claude" @(
        (Join-Path $env:USERPROFILE ".local\bin\fcc-claude.exe")
    )
    $fccPath = Find-Exe "fcc" @()
    $claudePath = Find-Exe "claude" @(
        (Join-Path $env:USERPROFILE "Documents\.local\bin\claude.exe"),
        (Join-Path $env:USERPROFILE ".local\bin\claude.exe")
    )
    $agyPath = Find-Exe "agy" @()

    if ($requested -eq "fcc") {
        if ($fccClaudePath) { return [pscustomobject]@{ Kind = "fcc-claude"; Path = $fccClaudePath } }
        if ($fccPath) { return [pscustomobject]@{ Kind = "fcc"; Path = $fccPath } }
        if ($claudePath) { return [pscustomobject]@{ Kind = "claude"; Path = $claudePath } }
        Write-Host "[fcc-agy] ERROR: None of 'fcc-claude', 'fcc', or 'claude' found (checked PATH and .local\bin). Aborting without fallback." -ForegroundColor Red
        exit 2
    }

    if ($requested -eq "agy") {
        if ($agyPath) { return [pscustomobject]@{ Kind = "agy"; Path = $agyPath } }
        Write-Host "[fcc-agy] ERROR: AGY backend requested, but 'agy' CLI was not found." -ForegroundColor Red
        exit 2
    }

    Write-Host "[fcc-agy] ERROR: Unsupported backend '$requested'." -ForegroundColor Red
    exit 2
}

function Test-ProxyReachable([string]$url) {
    try {
        $uri = [System.Uri]$url
        $client = New-Object System.Net.Sockets.TcpClient
        $async = $client.BeginConnect($uri.Host, $uri.Port, $null, $null)
        $connected = $async.AsyncWaitHandle.WaitOne(1000, $false)
        if ($connected) {
            $client.EndConnect($async)
            $client.Close()
            return $true
        }
        $client.Close()
        return $false
    }
    catch {
        return $false
    }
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
PROJECT: Craftory (Godot 4.7.2 C# / .NET 8.0, ImplicitUsings disabled — include explicit using directives like 'using System;' and any other required namespaces) at $repoRoot
RULES: No comments (// or ///) in .cs/.gdshader. Keep edits minimal and strictly scoped. Do not read unrelated files. Do NOT run terminal/build commands (the harness runs dotnet build automatically).
$fileHint
TASK:
$Task

OUTPUT: Return at most 5 concise bullets listing changed files and symbols.
"@

Write-Host "[fcc-agy] backend=$($resolved.Kind) | maxTurns=$MaxTurns | files=$($expandedFiles.Count)" -ForegroundColor Cyan

if ($DryRun) {
    Write-Host "[fcc-agy] DRY RUN path: $($resolved.Path)" -ForegroundColor Yellow
    Write-Host "[fcc-agy] DRY RUN prompt:" -ForegroundColor Yellow
    Write-Host $compactPrompt
    exit 0
}

if ($resolved.Kind -ne "agy" -and -not (Test-ProxyReachable $ProxyUrl)) {
    Write-Host "[fcc-agy] ERROR: FCC proxy not reachable at $ProxyUrl. Start fcc-server first. Aborting without fallback." -ForegroundColor Red
    exit 3
}

$extraBins = @(
    (Join-Path $env:USERPROFILE ".local\bin"),
    (Join-Path $env:USERPROFILE "Documents\.local\bin")
) | Where-Object { Test-Path $_ }
foreach ($bin in $extraBins) {
    if ($env:PATH -notlike "*$bin*") {
        $env:PATH = "$bin;$env:PATH"
    }
}

$prevBaseUrl = $env:ANTHROPIC_BASE_URL
$prevAuthToken = $env:ANTHROPIC_AUTH_TOKEN
$mutex = New-Object System.Threading.Mutex($false, "Global\FccAgyNimThrottle")
$acquired = $false

Push-Location $repoRoot
try {
    try {
        $acquired = $mutex.WaitOne([TimeSpan]::FromMinutes(5))
    }
    catch [System.Threading.AbandonedMutexException] {
        $acquired = $true
    }

    if (-not $acquired) {
        Write-Host "[fcc-agy] ERROR: Timed out waiting for NIM throttle lock." -ForegroundColor Red
        exit 4
    }

    $startTime = Get-Date

    if ($resolved.Kind -eq "fcc-claude" -or $resolved.Kind -eq "fcc") {
        $argsList = @("-p", $compactPrompt, "--allowedTools", "Edit,Write,Read", "--max-turns", "$MaxTurns")
        if (-not [string]::IsNullOrWhiteSpace($Model)) { $argsList += @("--model", $Model) }
        & $resolved.Path @argsList
    }
    elseif ($resolved.Kind -eq "claude") {
        $env:ANTHROPIC_BASE_URL = $ProxyUrl
        $env:ANTHROPIC_AUTH_TOKEN = "freecc"
        $argsList = @("-p", $compactPrompt, "--allowedTools", "Edit,Write,Read", "--max-turns", "$MaxTurns")
        if (-not [string]::IsNullOrWhiteSpace($Model)) { $argsList += @("--model", $Model) }
        & $resolved.Path @argsList
    }
    else {
        $argsList = @("-p", $compactPrompt, "--mode", "accept-edits", "--effort", $Effort, "--output-format", "text", "--disable-slash-commands")
        if (-not [string]::IsNullOrWhiteSpace($Model)) { $argsList += @("--model", $Model) }
        & $resolved.Path @argsList
    }

    $workerExit = $LASTEXITCODE
    $elapsed = [math]::Round(((Get-Date) - $startTime).TotalSeconds, 1)

    if ($CooldownSeconds -gt 0 -and $resolved.Kind -ne "agy") {
        Start-Sleep -Seconds $CooldownSeconds
    }

    if ($workerExit -ne 0) {
        Write-Host "[fcc-agy] ERROR: Worker '$($resolved.Kind)' failed with exit code $workerExit after ${elapsed}s. Aborting without fallback." -ForegroundColor Red
        exit $workerExit
    }

    if ($VerboseDiff -or $VerifyBuild) {
        Write-Host "`n[fcc-agy] git diff --stat:" -ForegroundColor Cyan
        & git -C $repoRoot diff --stat
    }

    if ($VerifyBuild) {
        Write-Host "`n[fcc-agy] Verifying dotnet build..." -ForegroundColor Cyan
        & dotnet build (Join-Path $repoRoot "craftory\Craftory.csproj") --nologo -v quiet
        if ($LASTEXITCODE -ne 0) {
            Write-Host "[fcc-agy] ERROR: BUILD FAILED (exit code $LASTEXITCODE)." -ForegroundColor Red
            exit $LASTEXITCODE
        }
        Write-Host "[fcc-agy] BUILD OK" -ForegroundColor Green
    }

    Write-Host "DONE: backend=$($resolved.Kind) | elapsed=${elapsed}s | files=$($expandedFiles -join ',')" -ForegroundColor Green
    exit 0
}
finally {
    if ($acquired) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
    $env:ANTHROPIC_BASE_URL = $prevBaseUrl
    $env:ANTHROPIC_AUTH_TOKEN = $prevAuthToken
    Pop-Location
}
