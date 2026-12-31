param(
    [ValidateSet('recommended', 'shortwall', 'empty')]
    [string]$Scenario = 'recommended',
    [int]$Repeats = 1,
    [string]$Stage = '',
    [switch]$AllStages,
    [string]$AttackStage = '',
    [switch]$AllAttackStages
)

if ($AllAttackStages -and $AllStages) { throw 'Use either -AllAttackStages or -AllStages, not both.' }
if ($AllAttackStages -and $AttackStage) { throw 'Use either -AllAttackStages or -AttackStage, not both.' }
if (($AllAttackStages -or $AttackStage) -and $Scenario -ne 'recommended') {
    throw 'Attack stages currently run only with the recommended force.'
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnetRoot = Join-Path $root '.tools\dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) {
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCommand) {
        throw "No .NET SDK found. Keep the portable .tools folder, or install .NET 10 SDK and rerun. See README."
    }
    $dotnet = $dotnetCommand.Source
    $dotnetRoot = Split-Path -Parent $dotnet
}
$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$project = Join-Path $root 'src\TowerDefense.Sim.Headless\TowerDefense.Sim.Headless.csproj'
$cliArgs = @('--scenario', $Scenario, '--repeats', $Repeats)
if ($AllAttackStages) {
    $cliArgs += '--all-attack-stages'
}
elseif ($AttackStage) {
    $cliArgs += @('--attack-stage', $AttackStage)
}
elseif ($AllStages) {
    $cliArgs += '--all-stages'
}
elseif ($Stage) {
    $cliArgs += @('--stage', $Stage)
}
& $dotnet run --project $project -c Release -- @cliArgs
exit $LASTEXITCODE
