$ErrorActionPreference = 'Stop'

# Launches the Godot 4.8 .NET prototype using the portable toolchain in .tools.
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnetRoot = Join-Path $root '.tools\dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$godot = Join-Path $root '.tools\godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe'
$gamePath = Join-Path $root 'game'

if (-not (Test-Path -LiteralPath $dotnet)) {
    throw "Local .NET SDK not found at $dotnet. Keep the .tools directory next to this script."
}
if (-not (Test-Path -LiteralPath $godot)) {
    throw "Godot 4.8 .NET not found at $godot. Keep the .tools directory next to this script."
}

$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

Write-Host 'Building TowerDefense.Game...'
& $dotnet build (Join-Path $root 'game\TowerDefense.Game.csproj') -c Debug --nologo -v minimal
if ($LASTEXITCODE -ne 0) {
    throw 'Game build failed.'
}

Write-Host 'Starting Godot...'
Start-Process -FilePath $godot -ArgumentList ('--path "{0}"' -f $gamePath) -WorkingDirectory $root | Out-Null
