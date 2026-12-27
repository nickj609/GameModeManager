![Copyright Nickj609l](https://img.shields.io/badge/Copyright-Nickj609-red) ![GitHub License](https://img.shields.io/github/license/nickj609/GameModeManager) ![GitHub Release](https://img.shields.io/github/v/release/nickj609/GameModeManager) ![Issues](https://img.shields.io/github/issues/nickj609/GameModeManager) ![GitHub Downloads (all assets, all releases)](https://img.shields.io/github/downloads/nickj609/GameModeManager/total) ![NuGet Version](https://img.shields.io/nuget/v/GameModeManager.Shared)

# GameModeManager
A Counter-Strike 2 server plugin to help administrators manage custom game modes, settings, and map rotations. 

Inspired by [CS2 Modded Dedicated Server by Kus](https://github.com/kus/cs2-modded-server) and the [CS2 Rock The Vote plugin by Abnerfs](https://github.com/abnerfs/cs2-rockthevote).

## Description
Tired of manually managing game modes, settings, and maps?

GameModeManager simplifies server administration for Counter-Strike 2 by providing:

- **Admin menus** for modes, maps, settings, actions and warmup. If [CS2-SimpleAdmin](https://github.com/daffyyyy/CS2-SimpleAdmin) is installed, its admin menu gets them too (optional).
- **Settings and actions from your own cfg files**: on/off settings, settings with a choice of values (Round time, Bot count), and one-off actions (Add bot CT, Swap teams). A comment header names and groups them, and each menu shows what's on now. Settings that need a restart or the next round offer to apply now, and ones that turn `sv_cheats` on ask first.
- **Rounds page**: pause and unpause, team timeouts, and replaying or going back to a round from the game's backups.
- **Works with [MatchZy](https://github.com/shobhit-pathak/MatchZy) and SharpTimer**: a `!matchzy` menu, MatchZy's own pause and restore during a match, and settings that would clash are hidden while it's loaded.
- **Works with [MOTDManager](https://github.com/nickj609/MOTDManager)**: your welcome message and rules in a window like the old MOTD, with a row for each page in `!game` and text for just one mode. It's a plugin of its own, not in the zip (optional).
- **Customizable rotation** of maps and game modes, with mode schedules.
- **Player voting** for settings and game modes.
- **Per-mode map pools** for [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser): RTV, nominate and map votes only offer the current mode's maps.
- **An optional [web panel](https://github.com/nickj609/GameModeManager-WebPanel)**: the admin menus, moderation and your community's home page in a browser.
- **Shared API** for cross-plugin development and integration.
- **Customization options** for rotation schedules, commands, voting styles, and languages.

This plugin is perfect for servers with a variety of custom content or those that want to give players more control over their experience.
  
## Enjoying the plugin?
Please drop a ⭐ star in the repository

![image](https://github.com/nickj609/GameModeManager/assets/32173425/4c1bef1e-ef13-4a30-b2eb-b02060535bcb)

## Credits
This plugin utilizes the [GameLoop.Vdf library](https://github.com/shravan2x/Gameloop.Vdf/) (licensed under the [MIT License](https://github.com/shravan2x/Gameloop.Vdf/blob/master/LICENSE)) for parsing the `gamemodes_server.txt` file, which is in [Valve Data Format](https://developer.valvesoftware.com/wiki/VDF).

The optional web panel and mission credits use [MySqlConnector](https://github.com/mysql-net/MySqlConnector) (licensed under the [MIT License](https://github.com/mysql-net/MySqlConnector/blob/master/LICENSE)) to read other plugins' MySQL databases with their own settings. Two things are written: a signed-in player's own skins (WeaponPaints), and the missions already paid for (GameModeManager's own table in cs2-store's database). Its player countries use [MaxMind.Db](https://github.com/maxmind/MaxMind-DB-Reader-dotnet) (licensed under the [Apache License 2.0](https://github.com/maxmind/MaxMind-DB-Reader-dotnet/blob/main/LICENSE)) to read [DB-IP](https://db-ip.com)'s free country database (licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)), which GameModeManager downloads to its own `data` folder; only the country code goes to the panel, never a player's IP.

Player votes (`!changemode`, `!changesetting`) are built in since 2.0.0: a PanoramaMenu Yes/No menu, or the game's own F1/F2 vote panel (`Votes.Style: "native"`, adapted from [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser)'s PanoramaVote, MIT). Earlier versions used the [CS2-CustomVotes](https://github.com/imi-tat0r/CS2-CustomVotes) plugin, which is no longer needed.

Vote settings (`Votes` in `GameModeManager.json`): `Enabled`, `GameModes`, `GameSettings`, `Style` (`menu` | `native`), `Percentage` (yes votes needed, % of eligible players, default 51), `Duration` (seconds, 30), `MinPlayers` (1), `Cooldown` (seconds before the same player can start another vote, 60), `AllowSpectators` (false), `AllowInWarmup` (false). One vote runs at a time, and none starts while a GG1MapChooser map vote is running.

For creating menus, this plugin utilizes the [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2) shared plugin API (`MenuManagerApi`, capability `menu:nfcore`). Versions before 2.0.0 used [MenuManagerAPI](https://github.com/Nickj609/MenuManagerAPI).

Lastly, a special thanks to the [CS2 Rock The Vote plugin by Abnerfs](https://github.com/abnerfs/cs2-rockthevote). The plugin's use of the dependency injection framework served as the core architecture for the development of this plugin.

## Menus
GameModeManager's menus use [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2), so they look like part of the game. Each player picks the style they like by typing `!menu`, and the server remembers it. Players don't need to install anything: the game downloads the menu files when they join. To change the colors, icons or map pictures, build [your own Workshop addon](https://github.com/nickj609/GameModeManager/wiki/Workshop-Addon).

| Panorama WASD | Panorama mouse |
| :-: | :-: |
| ![Panorama WASD menu](docs/images/menu-wasd.png) | ![Panorama mouse menu](docs/images/menu-mouse.png) |
| Move with `W` and `S`, select with `D` or `E`, go back with `A` and close with `R`. | Click a row to select it. Rows that open another page have an arrow, and long lists have page buttons at the bottom. |

| Panorama number keys | CS:GO style |
| :-: | :-: |
| ![Panorama number keys menu](docs/images/menu-digits.png) | ![CS:GO style menu](docs/images/menu-csgo.png) |
| Press `1` to `6` to select, `8` for back, `9` for next and `0` to close. | The classic number key menu. Press `1` to `7` to select, `8` for back, `9` for next and `0` to exit. |

Number key styles need the number keys bound once. When a player picks one, a short check walks them through it. `!menu` also has center-screen and chat styles.

Replies meant for one player, like a vote they cast, the current map or an admin's own change, also pop up as a notification in the top corner. Players can turn notifications off in `!menu`, and `Notifications` in `GameModeManager.json` sets whether the chat line still prints too.

The pictures in this README are illustrations, so details may differ slightly in-game.

## Map and Mode Votes
Players choose what to play next with [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser), which comes with GameModeManager.

![Map and mode vote](docs/images/vote.png)

- **Rock the vote:** type `!rtv` to ask for a new map. When enough players agree, a vote starts.
- **Nominate:** type `!nominate` and choose **Map** or **Mode** to suggest something for the next vote. One mode can be nominated at a time, and maps that aren't available are greyed out.
- **End-of-map vote:** a vote starts by itself near the end of a match, and it can offer more time on the current map.
- **Only the right maps:** votes and nominations only list maps from the current game mode, so a surf server won't offer a competitive map.
- **Change the mode by vote:** one other game mode can appear in the vote beside the maps, and if it wins, the server changes to it. Votes can also choose a map at random from the current mode.
- **Vote your way:** the ⚙ button at the top of the vote panel picks how each player votes: mouse, WASD, number keys or chat. Click it, or press `R` with WASD or `0` with number keys. **Auto** follows the style the player chose in `!menu`, and their `!menu` choice doesn't change.
- **Quick yes/no votes:** type `!changemap` or `!changemode` to pick from a list, or add a name to vote on it straight away, like `!changemode Gun Game`. Off until you set `Votes.Enabled` to `true` (and `Votes.GameModes` for modes).
- **Handy commands:** `!nextmap` shows what's next, `!timeleft` shows the time remaining, and `!game` puts these all in one menu, with the commands the current mode's plugins add.

Admins can start a random vote or a yes/no vote from **Start vote** in `!maps`, `!modes` and the admin menu.

With `Votes.Style` set to `"native"`, map and mode votes like `!changemap de_dust2` use the game's own F1/F2 vote panel instead of a menu. It shows who started the vote. Setting votes stay on the menu, because the game's panel can only ask "Change current level to …?".

![Yes/no vote on the game's F1/F2 panel](docs/images/vote-native.png)

<details>
<summary>Setup notes for server owners</summary>

<br>

GG1MapChooser is **required** since 2.0.0: it picks the maps, and GameModeManager picks the mode and decides when the map changes. GameModeManager 1.0.x had its own RTV and map menus, so stay on 1.0.x if you need those.

- **Map lists:** GameModeManager builds one map list per mode from your map groups in `cfg/GGMCmaps.tuning.json`. Change `weight`, `minplayers` and `maxplayers` there and your changes are kept. A `GGMCmaps.json` you had before GameModeManager is kept as a `.bak` file beside it. GG1's own pool vote can't be used with this.
- **Settings:** `MapChooser.Rtv` turns `!rtv` and `!nominate` off, and end-of-map votes and rotations keep working. For one mode, add `css_mapvote_rtv false` to its `<mode>_settings.cfg`. In `GameModes.List`, a mode's `InVotes: false` keeps it out of votes, `!nominate`, `!changemode` and random picks, and `InRotation: false` keeps it out of mode rotation. `MinPlayers` and `MaxPlayers` (off by default) keep it out of player votes and `!nominate` outside that player count, and player menus show it greyed out with the players it's for. Random picks prefer modes that fit. Choosing a mode by name in admin commands and menus ignores them. Admins and schedules can still choose it. `MapChooser.ModesInVotes` turns modes in votes off. `MapChooser.TriggerSecondsBeforeEnd` (default 60) and `TriggerKillsBeforeEnd` (default 13) set when the end-of-map vote starts on time-limited matches and arms race.
- **Map changes:** at the end of a match, GameModeManager changes to the winning map, or a random one if nobody voted, after a short countdown. With `Rotation.Enabled: false` it leaves the map alone. If nobody votes, the random pick can also land on the mode in the vote. GameModeManager announces the next map or mode itself, as a notification and a chat line (`MapChooser.NextMapMessages`).
- **Mode rotation:** with `Rotation.ModeRotation`, the mode changes every `ModeInterval` maps. On the map where it changes, `ModeVote: "random"` skips the map vote and picks a random mode, and `"vote"` makes every vote on that map, `!rtv` included, a vote on modes only. `CountSkippedMaps` decides whether maps left early count. Random picks and mode votes skip the last `RecentModes` modes played, so the same few modes don't keep coming back. Players are told at the start of that map's match.
- **Keep these GG1 settings:** the included config turns off `ChangeMapAfterWinDraw`, `ChangeMapAfterTimeLimit`, `RandomMapOnStart` and `LastDisconnectedChangeMap` so only GameModeManager changes the map, and uses the `wasd` menus the bridge needs.
- **GG1 updates:** GG1 isn't modified. A few features read its internals and log a warning or do nothing if an update changes them.
- **Vote panel text:** map and mode votes use the game's own "Change current level to …?" on the F1/F2 vote panel, which works for every player. Setting votes use the menu, unless you set `Votes.NativeTitleToken` to `#SFUI_vote_panorama_vote_default`: then they show their own question on the panel, like "Enable Alltalk?", and so do `!vote` questions with `Votes.NativeQuestions`. The text comes from each player's own `platform_english.txt` (in `Counter-Strike Global Offensive\game\csgo\resource`), so every player must download [this `platform_english.txt`](https://github.com/nickj609/GameModeManager/blob/main/bundle/csgo/resource/platform_english.txt) to that folder. A player without it sees no panel for those votes and can't vote on them, so only use this on servers where every player has the file. See [Vote Settings](docs/wiki/Configuration.md#vote-settings).
- **Changing to any map by name:** use an admin plugin like [CS2-SimpleAdmin](https://github.com/daffyyyy/CS2-SimpleAdmin)'s `!map`, or GG1's `ggmap`.

</details>

## CS2-SimpleAdmin (optional)
If you use [CS2-SimpleAdmin](https://github.com/daffyyyy/CS2-SimpleAdmin), its admin menu gets a **Manage game** section with everything in one place. Nothing else changes if you don't use it.

| Manage game | Rotation |
| :-: | :-: |
| ![Manage game section of the admin menu](docs/images/admin.png) | ![Rotation page of the admin menu](docs/images/admin-rotation.png) |
| Change or vote on maps and modes, turn settings on and off, run actions, and control warmup. While MatchZy is loaded, a MatchZy entry is added. | Turn map rotation, mode rotation, and RTV and nominate on or off, and choose how often modes change. These changes last until the server restarts. |

| Rounds |
| :-: |
| ![Rounds page of the admin menu](docs/images/admin-rounds.png) |
| Pause and unpause, team timeouts, and replaying or going back to a round, under Actions. |

- **Polls:** with SimpleAdmin, `!vote` asks players a question. One or two words make a yes/no vote, and with more, the first is the question and the rest are its answers: `!vote "Best map?" Mirage Inferno Nuke`.
- **To get the red panel shown here:** install the optional [PMM_SimpleAdmin](https://github.com/RRimmer/PMM_SimpleAdmin) plugin, which isn't in the zip, then restart the server fully. Its menu files are already in GameModeManager's Workshop addon, so players don't need anything extra. Without it, the same items appear in SimpleAdmin's normal menus.
- **Turning it off:** set `AdminPanel.Enabled` to `false` in `GameModeManager.json`.
- **Admin commands in the panel:** set `AdminPanel.CommandMenus` to `"admin"` and `!maps`, `!modes`, `!settings` and `!warmup` open their page of the red panel instead of GameModeManager's own menus. The default, `"default"`, keeps the regular menus, and `"admin"` falls back to them when SimpleAdmin or the panel isn't loaded.

## Web Panel (optional)
The [GameModeManager Panel](https://github.com/nickj609/GameModeManager-WebPanel) puts GameModeManager's admin menus in a browser, with a home page for your community. It's a separate program you run yourself, on a Windows PC, a Raspberry Pi or a Docker host.

![The web panel's servers page](https://raw.githubusercontent.com/nickj609/GameModeManager-WebPanel/main/docs/images/dashboard.png)

- **Everything the in-game menus do:** maps, modes, votes, settings, actions, rounds, warmup, rotation and MatchZy, with the same questions and warnings, and staff get exactly what their admin flags give them.
- **For your community:** a home page with every server, its players and a Connect button, your game modes with their settings and commands, player counts, where players come from, leaderboards for players and maps, bans, rules, pages of your own and public profiles.
- **Moderation with CS2-SimpleAdmin:** bans, mutes, gags and warnings, the chat log, player history, and ban appeals and player reports.
- **No open ports:** GameModeManager connects out to the panel, so it works on hosts that only give you game ports, and RCON never leaves the server.

It's off until you turn it on, and so is its console (`Panel.Console`, which also needs `-usercon` and an `rcon_password`): see [Panel Settings](https://github.com/nickj609/GameModeManager/wiki/Configuration#panel-settings) and the panel's [Installation](https://github.com/nickj609/GameModeManager-WebPanel/wiki/Installation) guide.

## Requirements
You need these on your server already, on Windows or Linux:
- [Metamod:Source](https://github.com/alliedmodders/metamod-source/) 2.0
- [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) **v1.0.378+** (the with-runtime build; GameModeManager 2.0.0+ targets .NET 10, so use 1.0.x on older servers)
- [MultiAddonManager](https://github.com/Source2ZE/MultiAddonManager), installed and turned on. It sends players the Workshop addon that menus need. GameModeManager adds that addon to its list by itself, and your other addons and its config stay as they are. To use your own addon instead, [build one](https://github.com/nickj609/GameModeManager/wiki/Workshop-Addon) and put its Workshop ID in `WorkshopAddon` in `GameModeManager.json` (comma-separated for several), or leave it empty to stop GameModeManager adding any. Only load one addon with these menu files: two would both replace the same files, so you can't be sure which styling players get.

Everything else is **in the release zip**, so copying it to `/csgo/` and restarting the server fully is enough:

| Included | Version | License | Purpose |
| --- | --- | --- | --- |
| [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2) | 1.3.01 | GPL v3 | Menus |
| [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser) | 1.8.1 | MIT | Map votes, RTV, nominate |
| [PMM_GG1MapChooser](https://github.com/RRimmer/PMM-GG1MapChooser) | 0.1.0 | GPL v3 | Draws votes and nominate on PanoramaMenu |

The links above have their source. Their licenses, and those of the libraries in the zip (MaxMind.Db, MySqlConnector, Gameloop.Vdf, Harmony and the bundled plugins' own), are in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt), at the zip's root and in GameModeManager's plugin folder. Their config files are set up to work together.

> [!WARNING]
> Installing or updating replaces these plugins and their config files: `MenuManagerCore.json`, `MenuManager_Modules_Translation.json`, `GG1MapChooser.json` and `PMM_GG1MapChooser.json`. It also replaces cfgs with the same names in `cfg/settings/`, `cfg/actions/` and `cfg/warmup/`. **Back them up first if you've customized them.**

## Commands
<details>
<summary>Server Commands</summary>
	
<br>

| Command                                       | Description                                                                                              |
| :-------------------------------------------- | :------------------------------------------------------------------------------------------------------- |
| `css_gamemode <mode>` | Sets the current mode.                                                                                   |
| `css_warmupmode <mode>` | Schedules and sets the game mode to be used during the warmup period. `none` turns warmup off for this map or mode, and `random` picks a different warmup each time. Put it in a mode's or map's cfg.                                    |
| `css_warmup_minplayers <n>` | For a mode's or map's cfg: warmup waits for this many players (see `Warmup.MinPlayers`). |
| `css_warmup_ready <true\|false> [percent]` | For a mode's or map's cfg: ready-up in warmup on or off (see `Warmup.Ready`). |
| `css_endwarmup` | Ends the custom warmup mode, transitioning to the scheduled or default game mode.                        |
| `css_startwarmup <mode>` | Immediately starts a custom warmup mode with the specified mode.                                         |
| `css_timelimit <true\|false> <seconds>` | Enables or disables a time limit for the map. Optionally, you can specify the time limit in seconds (above 0). Without it, the time left on `mp_timelimit` is used, so that can't be 0. |
| `css_mapvote_auto <true\|false>` | Turns the automatic end-of-map vote on or off for the current mode (for mode cfgs).                      |
| `css_mapvote_extend <true\|false>` | Offers "extend map" in map votes or not for the current mode (for mode cfgs).                            |
| `css_mapvote_rtv <true\|false>` | Turns `!rtv` and `!nominate` on or off for the current mode. Put it in the mode's `<mode>_settings.cfg`. A new mode starts with it on. |
| `css_replace_bots` | For a setting's cfg: kicks the bots and adds the same number back, so settings that only apply to new bots (like `bot_difficulty`) apply to all of them. |
| `css_store_hidelegs <true\|false>` | For a mode's `<mode>_settings.cfg`: players wearing an agent from cs2-store don't see their own legs in this mode, from their next spawn. For surf, where the store undoes SharpTimer's hidden legs. A new mode starts with it off. Added in 2.7.0. |
| `css_gmm_status` | Shows what GameModeManager found on the server: plugins, map list, Workshop addon and settings. Include it in bug reports. |

</details>
	
<details>
<summary>Admin Commands</summary>

<br>

| Command                                   | Description                                                                                                            |
| :---------------------------------------- | :--------------------------------------------------------------------------------------------------------------------- |
| `!maps` | Displays an admin menu to change to one of the current mode's maps or start a map vote.                                |
| `!modes` | Displays an admin menu to change the game mode or start a vote on one.                                                 |
| `!settings` | Displays an admin menu of custom game settings, each shown as on or off: pick one to turn it the other way, or start a vote on that.                              |   
| `!mode <mode name> [map]` | Changes the game mode to the mode specified. For example, for **mg_surf** you would do **!mode surf**. Add a map from that mode's list to start on it, like **!mode surf surf_beginner**. |    
| `!warmup` | Displays an admin menu to start, schedule or end warmup.                                                               |
| `!timelimit <true\|false> <seconds>` | Sets the time limit for the current map.                                                                               |
| `!setting <enable\|disable> <setting name>` | Enables or disables a custom game setting. For example, for **enable_movement_unlock.cfg** you would do **!setting enable movement_unlock**. |
| `!setting set <setting name> <value>` | Sets a value setting, like **!setting set "Round time" "5 minutes"**. See the FAQ, "How do I add custom settings?" |
| `!vote "<question>" [answers]` | With CS2-SimpleAdmin: asks everyone a question, with your answers or yes and no. Needs `@css/generic` and `Votes.Enabled`. |

</details>

<details>
<summary>Player Commands</summary>

<br>

| Command        | Description                                                              |
| :------------- | :----------------------------------------------------------------------- |
| `!game` | Menu of player commands, including GG1MapChooser's RTV, Nominate, Next map and Time left, the commands the current mode's plugins add, and Language. |
| `!currentmap` | Displays the current map.                                                |
| `!motd`, `!rules`, `!agree` | Shows your own pages, and agrees to them. From [MOTDManager](https://github.com/nickj609/MOTDManager), an optional plugin, where you choose the commands. |
| `!currentmode` | Displays the current game mode.                                          |
| `!menu` | Choose your menu style. |
| `!changemap` | Menu of the current mode's maps; picking one starts a yes/no vote to change to it. Off by default (`Votes.Enabled`). |
| `!changemode` | Menu of modes; picking one starts a yes/no vote to change to it. Off by default (`Votes.Enabled` and `Votes.GameModes`). |
| `!changesetting` | Menu of settings, each shown as on or off; pick one to start a vote on turning it the other way. Off by default (`Votes.Enabled` and `Votes.GameSettings`). |
| `!ready` / `!unready` | In a warmup with ready-up (`Warmup.Ready`): says you're ready, or not any more. The warmup ends once enough players are. |
| `!actions` | Menu of actions: the Rounds page (pause, timeouts, replaying a round) and the cfgs in `cfg/actions/`, like adding a bot. Admins run them; players see only the ones they can run or vote on. |
| `!matchzy` | While [MatchZy](https://github.com/shobhit-pathak/MatchZy) is loaded: its practice tools in practice, your match commands otherwise (ready, pause, timeouts, coach), and Match controls for admins with `@css/config`. |

RTV, nominate (the current mode's maps), next map and time left come from GG1MapChooser: `!rtv`, `!nominate`, `!nextmap`, `!timeleft`.

</details>

# Getting Started
> [!IMPORTANT]
> If this is your first time setting up a modded server, I highly suggest checking out the [CS2-Modded-Server Repo by Kus](https://github.com/kus/cs2-modded-server). It's a great resource for understanding how to set up custom game modes, which aren't included with this plugin. Additionally, it includes a preconfigured version of this plugin for beginners.

To get started, make sure all of the following prerequisites are met:

- All of your mode config files are located in `/csgo/cfg/`.
- Both [Metamod:Source](https://github.com/alliedmodders/metamod-source/) and [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) are installed.
- Your `gamemodes_server.txt` or custom map group file is in [VDF Format](https://developer.valvesoftware.com/wiki/VDF) and contains a list of map groups.

## Installation
1. Download the [Latest Release](https://github.com/nickj609/GameModeManager/releases/latest). 
2. Copy the `addons` and `cfg` folders to `/csgo/`. Files with the same names are replaced, so back up the cfgs you changed first.
3. Update each game mode configuration file (i.e. comp.cfg) to include `css_gamemode <mode>`.
4. Restart the server fully. A plugin reload isn't enough.
5. Set up `GameModeManager.json`, which that start made. After changing it, restart or run `css_plugins reload GameModeManager`.
6. Run `css_gmm_status` in the server console. It shows anything that's missing.

For more information about the configuration of this plugin and the use of the [Shared API](https://github.com/nickj609/GameModeManager/wiki/Shared-API), see our [Wiki](https://github.com/nickj609/GameModeManager/wiki).

## Upgrading
GameModeManager follows [Semantic Versioning](https://semver.org): a patch release only fixes things, a minor release adds features and settings without removing any, and only a major release (3.0) removes or changes what you use. The [`GameModeManager.Shared`](https://www.nuget.org/packages/GameModeManager.Shared) API has the same version. Each release's notes say what to do beyond copying the files in, and [Upgrading](https://github.com/nickj609/GameModeManager/wiki/Upgrading) has the notes for every version and the GameModeManager version each web panel feature needs.

# Need Help?
If you have a question, check out our [FAQ](https://github.com/nickj609/GameModeManager/wiki/FAQ-(Frequently-Asked-Questions)) and if you still need help, [create a new issue](https://github.com/nickj609/GameModeManager/issues/new/choose).
