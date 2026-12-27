# Contributing to GameModeManager

Thanks for helping. By taking part you agree to the [Code of Conduct](CODE_OF_CONDUCT.md). Security problems go in a private report, not an issue: see [SECURITY.md](SECURITY.md).

## Issues
Search the [issues](https://github.com/nickj609/GameModeManager/issues) first, then open one from a template. For a bug, give the steps, what `css_gmm_status` prints, and the lines from that day's log in `csgo/addons/counterstrikesharp/logs`, without tokens or IP addresses. For a feature, say what problem it solves on your server.

## Build and test
You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). PanoramaMenuManager's API is built from source, so clone it beside this repository first, at the version the workflows use:

```bash
git clone https://github.com/nickj609/GameModeManager
git clone --branch MenuManagerCS2-1.3.01 https://github.com/RRimmer/PanoramaMenuManagerCS2
cd GameModeManager
dotnet build GameModeManager.sln -c Release            # the plugin, its API, the tests and the tools, with no warnings
dotnet test GameModeManager.sln -c Release --no-build  # the tests that run without a game server
```

The build writes the release's layout to `src/GameModeManager/bin/Release/`. Pull requests also run these, on Windows and Linux, and so can you with PowerShell:

| Script in `.github/scripts` | Checks |
| --- | --- |
| `check-translations.ps1` | Every language has every text, with the same arguments |
| `check-menu-labels.ps1` | Menu rows fit 24 characters in every language |
| `check-integrations.ps1` | The members GameModeManager uses in other plugins and CounterStrikeSharp are still there |
| `check-bundle.ps1` | The bundled plugins' files are the recorded ones |
| `check-docs.ps1` | Tables, links (to headings too) and examples in the docs |

Most of the plugin needs a game server. Say in the pull request what you tried on one, on which map and mode, or that you couldn't.

The menus' look is the Workshop addon, built on Windows with `tools/build-menu-addon.ps1`: see [Workshop Addon](docs/wiki/Workshop-Addon.md). Clone [MOTDManager](https://github.com/nickj609/MOTDManager) beside this repository too, or the addon is built without its pages.

## Code
* **Folders are features** (`Votes/`, `Warmup/`, `Rotation/`), each with its logic, commands and menus. Code that uses another plugin goes in `Integrations/<Plugin>/`, and shared helpers in `Common/`.
* **Use other plugins through their API, commands or config.** When only a private member will do, list it in that plugin's `*Members.cs`, so CI notices when an update changes it.
* **Game calls stay on the game thread.** From a `Task`, go back with `Server.NextWorldUpdate`, which also runs on a sleeping server, or `Server.NextFrame`.
* **Every text a player sees is translated.** Add it to all 13 files in `src/GameModeManager/lang/`, and format it the way `en.json` does.
* **Comments say why**, in plain English. The code says what.
* **Tests** (xUnit) go in `tests/GameModeManager.Tests`: add one with a bug fix when the code runs without a game server.
* **A change to `GameModeManager.Shared`** adds members and never removes or renames one before the next major version.

## Pull requests
Branch from `main` (`feature/...` or `fix/...`) and open the pull request against `main` with the template: Upgrade notes, Features, Bug Fixes and Misc. They become the release notes. When what people see or do changes, update [the wiki pages](docs/wiki) in the same pull request: they're published with the release.

## Releases
Versions follow [semantic versioning](https://semver.org). Merging a new `ModuleVersion` (in `src/GameModeManager/Plugin.cs`) to `main` publishes the release: see [the checklist](docs/RELEASE_CHECKLIST.md).
