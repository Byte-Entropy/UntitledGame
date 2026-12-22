param(
    [ValidateSet("all", "test", "bench", "audit")]
    [string]$Mode = "all",

    [ValidateSet("all", "both", "err", "wrn")]
    [string]$Level = "all",

    [switch]$NoLogFile
)

$ErrorActionPreference = "Stop"
$proj = Join-Path $PSScriptRoot "tools\Craftory.Suite\Craftory.Suite.csproj"
$suiteArgs = @("--mode", $Mode, "--level", $Level)
if ($NoLogFile) {
    $suiteArgs += "--no-log"
}

& dotnet run -c Release --project $proj -- @suiteArgs
exit $LASTEXITCODE
