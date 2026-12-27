$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $Root
$GodotDir = Join-Path $Root '.tools/Godot_v4.8-stable_mono_win64'
$Editor = Join-Path $GodotDir 'Godot_v4.8-stable_mono_win64_console.exe'
$env:DOTNET_CLI_HOME = "$Root/.tools/cli"
$env:NUGET_PACKAGES = "$Root/.tools/packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = 0
$env:MSBUILDDISABLENODEREUSE = 1
$env:UseSharedCompilation = 'false'
function Confirm-ExitCode([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed ($LASTEXITCODE)" }
}
