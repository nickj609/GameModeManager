# Release checklist

Merging to `main` publishes a release when the version is new, so go through this first.

## Before merging
- [ ] Set the new version in `src/GameModeManager/Plugin.cs` (`ModuleVersion`). The NuGet package uses the same number. Versions follow [SemVer](https://semver.org): a patch for fixes, a minor version for new features or API members, a major one for removed or changed API members or settings. `.github/scripts/check-version.ps1` (in the release workflow) fails when `src/GameModeManager.Shared` changed since the last release and the version didn't.
- [ ] The pull request's checks pass, including the bundled plugin and Kus config checks.
- [ ] Bundled plugins updated? Take the files from their authors' own release, run `.github/scripts/check-bundle.ps1 -Update`, and look over the changed lines in `bundle/CHECKSUMS.txt`. Update their versions, and any library they add, in `THIRD-PARTY-NOTICES.txt` (the package script fails when it doesn't list the versions of GameModeManager's own libraries).
- [ ] The plugins that aren't bundled still have what GameModeManager uses. CI only checks the bundled ones and CounterStrikeSharp, so check CS2-SimpleAdmin, PMM_SimpleAdmin, cs2-store, VIPCore and MatchZy against the server repo's copies: `.github/scripts/check-integrations.ps1 -Server <server repo>\game\csgo\addons\counterstrikesharp` prints no problem. K4-System and WeaponPaints are read only through their databases, so test the panel's Ranks and Skins pages instead.
- [ ] `scripts\Check-Visuals.ps1` in the server repo prints nothing. It covers the addon's build and upload, map pictures, screenshots and the README's versions.
- [ ] If menu files changed, you've seen the uploaded addon on a PC that isn't using your local build.
- [ ] Tested on the test server with `.\test-build.ps1`: `css_pmm_gg1`, `!game`, `!modes`, `!rtv`, `!nominate`, `!menu`, a match ending, a workshop map change, `css_plugins reload GameModeManager` followed by `!rtv`, and the panel on an empty server that has gone to sleep.
- [ ] If `docs/wiki` changed, it reads correctly. It replaces the wiki, and a page removed there is removed from the wiki too.
- [ ] A new PanoramaMenuManager version? Its commit is in `release.yml`, `ci.yml` and `codeql.yml` (`git rev-list -n1 <tag>` in its repository), and its tag in `CONTRIBUTING.md`.
- [ ] The pull request description is ready, because it becomes the release notes. Anything a server owner or a plugin using the API must do beyond copying the files in goes under **Upgrade notes**, and in `docs/wiki/Upgrading.md` with a row in its panel table when the web panel uses something new.

## After merging
- [ ] The release and its zip are on GitHub.
- [ ] Paste the Discord post from the Actions run's summary into the channel.
- [ ] The new version of `GameModeManager.Shared` is on NuGet and in the repo's Packages list.
- [ ] Install the release in the server repo's `bisect` branch and deploy it.
- [ ] Close the issues it fixes, and tell Kus if it affects his repo.
