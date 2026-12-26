param(
    [ValidateSet('recommended', 'shortwall', 'empty')]
    [string]$Scenario = 'recommended',
    [int]$Repeats = 1
)

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnetRoot = Join-Path $root '.tools\dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$env:DOTNET_ROOT = $dotnetRoot
$env:PATH = "$dotnetRoot;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$project = Join-Path $root 'src\TowerDefense.Sim.Headless\TowerDefense.Sim.Headless.csproj'
& $dotnet run --project $project -c Release -- --scenario $Scenario --repeats $Repeats
exit $LASTEXITCODE
