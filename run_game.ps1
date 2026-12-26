$ErrorActionPreference = 'Stop'

# Launches the Godot 4.8 .NET prototype. Uses the portable toolchain in .tools
# when present, otherwise the system .NET SDK and GODOT_BIN (or a portable copy).
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnetRoot = Join-Path $root '.tools\dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$godot = Join-Path $root '.tools\godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe'
$gamePath = Join-Path $root 'game'

if (-not (Test-Path -LiteralPath $dotnet)) {
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCommand) {
        throw "No .NET SDK found. Keep the portable .tools folder, or install .NET 10 SDK and rerun. See README."
    }
    $dotnet = $dotnetCommand.Source
    $dotnetRoot = Split-Path -Parent $dotnet
}
if (-not (Test-Path -LiteralPath $godot)) {
    if ($env:GODOT_BIN -and (Test-Path -LiteralPath $env:GODOT_BIN)) {
        $godot = $env:GODOT_BIN
    }
    else {
        throw "Godot 4.8 .NET was not found. Keep the portable .tools folder, or install Godot 4.8 .NET and set GODOT_BIN to its executable. See README."
    }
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
