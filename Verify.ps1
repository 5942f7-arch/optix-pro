$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
if (Test-Path .tools/dotnet/dotnet.exe) {
    $env:DOTNET_ROOT = "$PSScriptRoot\.tools\dotnet"
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
}
New-Item -ItemType Directory logs -Force | Out-Null
$log = Join-Path $PSScriptRoot ("logs/verify-" + (Get-Date -Format yyyyMMdd-HHmmss) + ".log")
function Invoke-OptixCheck {
    param([string]$Program,[string[]]$Arguments)
    "$Program $Arguments" | Tee-Object -FilePath $log -Append
    & $Program @Arguments 2>&1 | Tee-Object -FilePath $log -Append
    $code = $LASTEXITCODE
    "Exit code $code" | Tee-Object -FilePath $log -Append
    if ($code -ne 0) { exit $code }
}
Invoke-OptixCheck dotnet @("build","Optix.slnx","-c","Release")
Invoke-OptixCheck dotnet @("tests/Optix.Tests/bin/Release/net10.0/Optix.Tests.dll","logs/workspace.json")
Invoke-OptixCheck dotnet @("tests/Optix.UiTests/bin/Release/net10.0-windows/Optix.UiTests.dll")
Write-Host $log
