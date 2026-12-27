# Upgrading
How GameModeManager's versions work, how to update a server, what to know when coming from an older version, and which version the web panel needs.

## Versions
GameModeManager follows [Semantic Versioning](https://semver.org): MAJOR.MINOR.PATCH.

| Part | Changes when | What you do |
| --- | --- | --- |
| Patch (2.7.1) | Fixes only | Copy the new files in |
| Minor (2.8.0) | New features, settings or API members. Nothing you use goes away | Copy the new files in. New settings are added to your `GameModeManager.json` with their defaults |
| Major (3.0.0) | A setting, command or API member is removed or works differently | Read that release's upgrade notes first |

The NuGet package [`GameModeManager.Shared`](https://www.nuget.org/packages/GameModeManager.Shared) has the plugin's version, so a plugin built against 2.6.0 keeps working with every later 2.x. See [Shared API](Shared-API).

## Updating a server
1. Back up `addons/counterstrikesharp/configs/plugins/GameModeManager/`, with your `GameModeManager.json` and `panel-secrets.json`. The zip replaces these, so back them up too if you changed them:
   - The cfgs it has in `cfg/settings/`, `cfg/actions/` and `cfg/warmup/`. Your own files with other names stay.
   - The bundled plugins' configs: `MenuManagerCore.json`, `MenuManager_Modules_Translation.json`, `GG1MapChooser.json` and `PMM_GG1MapChooser.json`.
2. Copy the zip's `addons` and `cfg` folders to `/csgo/`, then put back the cfgs and bundled configs you changed.
3. Restart the server fully. `css_plugins reload` isn't enough: it doesn't reload what's in `shared/`, and PMM_GG1MapChooser's Harmony patches need a restart.
4. Run `css_gmm_status` in the server console. It shows the version, and any plugin GameModeManager can't fully use.

On its first start, GameModeManager adds the new settings to `GameModeManager.json` and keeps the old file as `GameModeManager.json.v<old version>.bak`. Values you set are never changed. It won't load a config older than version 12: let it write a new one, then copy your settings across.

## Going back a version
1. Stop the server and copy the older zip's `addons` and `cfg` folders to `/csgo/`, then put back the cfgs and bundled configs you changed.
2. When the config version changed between the two, put `GameModeManager.json.v<old version>.bak` back as `GameModeManager.json`. An older version also reads a newer file, and leaves out the settings it doesn't know.
3. Start the server, and run `css_gmm_status`.

The web panel works with 2.4.0 and newer, so it doesn't have to go back too.

A release's own notes start with what to do when it needs more than this, under **Upgrade notes**.

## Upgrade notes
### 2.7.0
- **Needs CounterStrikeSharp 1.0.378 or newer.** An older one refuses to load the plugin and names the version it needs.
- Admins and groups added from the panel with flags separated by spaces were saved as one flag that gives nothing. Add those again.
- `Panel.Allow` is added to your config, with everything allowed as before. The config version stays 19.
- **The panel's console stays on if it was on.** `Panel.Console` is off by default now, but 2.4.0 to 2.6.0 wrote `true` into `GameModeManager.json`, and your values are kept. If you don't use the console, set it to `false`.
- The bundled cfgs for all-talk, buying, dropping knives and auto-bunnyhop, and the `dm` and `scoutz_only` warmups, changed. If you changed yours, compare them before you put them back: a setting run on each round start (`exec_after_round_start`) now ends with its mode instead of carrying over.
- A database error, a typo in `GGMCmaps.tuning.json` or a missing GG1MapChooser no longer takes other features with it, and the log says what to fix.
- The log now names settings in `GameModeManager.json` that don't exist (a misspelled name, or one from an older version) and modes whose cfg isn't there. Nothing else changes for them: they did nothing before either.
- A `gamemodes_server.txt` without a "mapgroups" block with maps stops the plugin from loading, as a missing file does. It loaded with no modes before.
- **Shared API:** read-only views of the modes, maps, map groups and settings. The writable `Modes`, `Maps`, `MapGroups` and `Settings`, and the models' setters, are `[Obsolete]`: plugins built against 2.7.0 get a warning for them, and they keep working until 3.0. See [Moving to the read-only members](Shared-API#moving-to-the-read-only-members).
- The zip has `THIRD-PARTY-NOTICES.txt` and `LICENSE` at its root and in GameModeManager's plugin folder.

### 2.5.0
- Config version 19. New `Panel` settings for the panel's Skins and Store pages, and `DatabaseTls`.

### 2.4.0
- The optional [web panel](https://github.com/nickj609/GameModeManager-WebPanel): new `Panel` settings (config version 18), off until you turn them on. See [Panel Settings](Configuration#panel-settings).

### 2.1.0
- **Shared API:** `time_limit:api` (`ITimeLimitApi`) is gone. GameModeManager still runs `!timelimit` and the end-of-map timing itself.

### 2.0.0
- **Needs CounterStrikeSharp 1.0.369 or newer** (the with-runtime build): GameModeManager targets .NET 10. Use 1.0.x on older servers.
- Menus use [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2), which the zip includes, instead of MenuManagerAPI, and need [MultiAddonManager](https://github.com/Source2ZE/MultiAddonManager) for their Workshop addon.
- Player votes are built in, so CS2-CustomVotes isn't needed any more.
- Map votes, RTV and nominate come from [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser), in the zip. **Shared API:** `rtv:api` (`IRTVApi`) is gone; use GG1MapChooser's `ggmc:api`.

## The web panel
The panel and GameModeManager talk over one protocol (version 1), so every panel release works with GameModeManager 2.4.0 or newer. Each panel feature needs the GameModeManager version below, or newer, on that server; the panel's own [Configuration](https://github.com/nickj609/GameModeManager-WebPanel/wiki/Configuration) page says the same for each page.

| GameModeManager | What it adds on the panel |
| --- | --- |
| 2.3.x and older | Nothing: they have no panel agent |
| 2.4.0 | The server on the panel: its status, events and admin commands |
| 2.4.1 | Discord posts show the picture of the map a mode change goes to |
| 2.5.0 | Skins (WeaponPaints), Store (cs2-store), VIP (VIPCore), Ranks & missions (K4-System) |
| 2.6.0 | Linked accounts and shared IPs (CS2-SimpleAdmin), K4-System's Kills board, stats and achievements |
| 2.7.0 | Agents in the Store, ban appeals sent to the staff of the server that banned, K4-System's K/D and HS% boards, how each mode is set up, commands and a live status while an empty server sleeps, and `Panel.Allow`: the panel turns off what a server doesn't take |

Update GameModeManager on every server when you update the panel, so each page works on all of them.
