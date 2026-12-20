# Fails when a plugin GameModeManager uses no longer has a member it binds to, with the same kind, type and signature, so an
# update can't break it unnoticed. The members are listed in src/GameModeManager (Common/PluginContracts.cs names each
# plugin's list); tools/IntegrationCheck reads the DLLs as metadata and checks them the way the plugin does at load.
# With no options it checks the bundled plugins and the CounterStrikeSharp package GameModeManager builds against.
#   -Server <addons/counterstrikesharp>  Every plugin on a server, or a copy of its folder (the server repo's game/csgo/...)
#   -Css <CounterStrikeSharp.API.dll>     Another CounterStrikeSharp, such as a new release's
# Runs on Windows PowerShell 5.1 and PowerShell 7.
param(
    [string]$Server,
    [string]$Css
)

$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$arguments = @()
if ($Server) { $arguments += @("--server", (Resolve-Path $Server).Path) }
if ($Css) { $arguments += @("--css", (Resolve-Path $Css).Path) }

Push-Location $repo
try {
    & dotnet run --project (Join-Path $repo "tools/IntegrationCheck") -c Release -- @arguments
    $code = $LASTEXITCODE
}
finally {
    Pop-Location
}
exit $code
