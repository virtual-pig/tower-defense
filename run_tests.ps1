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

& $dotnet test (Join-Path $root 'TowerDefense.sln') -c Release --nologo -v minimal
exit $LASTEXITCODE
