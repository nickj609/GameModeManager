> [!IMPORTANT]
> On the first load, a configuration file will be created in `csgo/addons/counterstrikesharp/configs/plugins/GameModeManager/GameModeManager.json`.
<details>
<summary><b>Click to see Default Values</b></summary>
	
```json
{
  "Version": 19,
  "WorkshopAddon": "3831211166",
  "Maps": {
    "Delay": 5,
    "Default": "de_dust2"
  },
  "Votes": {
    "Enabled": false,
    "GameModes": false,
    "GameSettings": false,
    "Style": "menu",
    "Percentage": 51,
    "Duration": 30,
    "MinPlayers": 1,
    "Cooldown": 60,
    "AllowSpectators": false,
    "AllowInWarmup": false,
    "NativeTitleToken": "",
    "NativeQuestions": false
  },
  "MapChooser": {
    "GeneratePools": true,
    "TriggerSecondsBeforeEnd": 60,
    "TriggerKillsBeforeEnd": 13,
    "Rtv": true,
    "ModesInVotes": true,
    "NextMapMessages": true
  },
  "AdminPanel": {
    "Enabled": true,
    "CommandMenus": "default"
  },
  "Notifications": {
    "Enabled": true,
    "Chat": true
  },
  "Settings": {
    "Enabled": true,
    "Folder": "settings",
    "Hidden": []
  },
  "Actions": {
    "Enabled": true,
    "Folder": "actions",
    "Rounds": true,
    "RoundsPermission": "@css/generic"
  },
  "Warmup": {
    "Enabled": true,
    "Time": 60,
    "PerMap": false,
    "MinPlayers": 0,
    "Ready": false,
    "ReadyPercent": 100,
    "Default": {
      "Name": "Deathmatch",
      "Config": "warmup/dm.cfg"
    },
    "List": [
      {
        "Name": "Deathmatch",
        "Config": "warmup/dm.cfg"
      },
      {
        "Name": "Knives Only",
        "Config": "warmup/knives_only.cfg"
      },
      {
        "Name": "Scoutz Only",
        "Config": "warmup/scoutz_only.cfg"
      }
    ]
  },
  "Commands": {
    "Maps": true,
    "Mode": true,
    "Modes": true,
    "TimeLimit": true
  },
  "Rotation": {
    "Enabled": true,
    "WhenServerEmpty": false,
    "CustomTimeLimit": 600,
    "ModeRotation": false,
    "ModeInterval": 4,
    "ModeVote": "random",
    "CountSkippedMaps": false,
    "RecentModes": 2,
    "ModeSchedules": false,
    "Schedule": [
      {
        "Time": "10:00",
        "Mode": "Casual"
      },
      {
        "Time": "15:00",
        "Mode": "Practice"
      },
      {
        "Time": "17:00",
        "Mode": "Competitive"
      }
    ]
  },
  "GameModes": {
    "Default": {
      "Name": "Casual",
      "Config": "casual.cfg",
      "DefaultMap": null,
      "MapGroups": [
        "mg_active",
        "mg_comp"
      ],
      "InVotes": true,
      "InRotation": true,
      "MinPlayers": 0,
      "MaxPlayers": 0
    },
    "MapGroupFile": "gamemodes_server.txt",
    "List": [
      {
        "Name": "45",
        "Config": "45.cfg",
        "DefaultMap": "3276886893",
        "MapGroups": [
          "mg_45"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "1v1",
        "Config": "1v1.cfg",
        "DefaultMap": "3070253400",
        "MapGroups": [
          "mg_1v1"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Armsrace",
        "Config": "ar.cfg",
        "DefaultMap": "ar_pool_day",
        "MapGroups": [
          "mg_gg"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Awp",
        "Config": "awp.cfg",
        "DefaultMap": "3142070597",
        "MapGroups": [
          "mg_awp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Aim",
        "Config": "aim.cfg",
        "DefaultMap": "3084291314",
        "MapGroups": [
          "mg_aim"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Battle",
        "Config": "battle.cfg",
        "DefaultMap": "3070253400",
        "MapGroups": [
          "mg_battle"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Battle Royale",
        "Config": "br.cfg",
        "DefaultMap": "3070253400",
        "MapGroups": [
          "mg_battleroyale"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Bhop",
        "Config": "bhop.cfg",
        "DefaultMap": "3088973190",
        "MapGroups": [
          "mg_bhop"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Casual",
        "Config": "casual.cfg",
        "DefaultMap": "de_dust2",
        "MapGroups": [
          "mg_active",
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Casual 1.6",
        "Config": "Casual-1.6.cfg",
        "DefaultMap": "3212419403",
        "MapGroups": [
          "mg_Casual-1.6"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Competitive",
        "Config": "comp.cfg",
        "DefaultMap": "de_dust2",
        "MapGroups": [
          "mg_active",
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Course",
        "Config": "course.cfg",
        "DefaultMap": "3070455802",
        "MapGroups": [
          "mg_course"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Deathmatch",
        "Config": "dm.cfg",
        "DefaultMap": "de_mirage",
        "MapGroups": [
          "mg_dm"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Deathmatch (Valve)",
        "Config": "dm-valve.cfg",
        "DefaultMap": "de_mirage",
        "MapGroups": [
          "mg_dm"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Deathrun",
        "Config": "deathrun.cfg",
        "DefaultMap": "3164611860",
        "MapGroups": [
          "mg_deathrun"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Executes",
        "Config": "executes.cfg",
        "DefaultMap": "de_mirage",
        "MapGroups": [
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "GG",
        "Config": "gg.cfg",
        "DefaultMap": "ar_pool_day",
        "MapGroups": [
          "mg_gg"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "HE Only",
        "Config": "he.cfg",
        "DefaultMap": "3089842427",
        "MapGroups": [
          "mg_he"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Hide N Seek",
        "Config": "hns.cfg",
        "DefaultMap": "3097563690",
        "MapGroups": [
          "mg_hns"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "KreedZ",
        "Config": "kz.cfg",
        "DefaultMap": "3086304337",
        "MapGroups": [
          "mg_kz"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Minigames",
        "Config": "minigames.cfg",
        "DefaultMap": "3082120895",
        "MapGroups": [
          "mg_minigames"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Practice",
        "Config": "prac.cfg",
        "DefaultMap": "de_dust2",
        "MapGroups": [
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Prefire",
        "Config": "prefire.cfg",
        "DefaultMap": "de_inferno",
        "MapGroups": [
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Retakes",
        "Config": "retake.cfg",
        "DefaultMap": "de_dust2",
        "MapGroups": [
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "ScoutzKnivez",
        "Config": "scoutzknivez.cfg",
        "DefaultMap": "3073929825",
        "MapGroups": [
          "mg_scoutzknivez"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Surf",
        "Config": "surf.cfg",
        "DefaultMap": "3082548297",
        "MapGroups": [
          "mg_surf"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Soccer",
        "Config": "soccer.cfg",
        "DefaultMap": "3070198374",
        "MapGroups": [
          "mg_soccer"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Tournament",
        "Config": "tournament.cfg",
        "DefaultMap": "de_dust2",
        "MapGroups": [
          "mg_active"
        ],
        "InVotes": true,
        "InRotation": true
      },
      {
        "Name": "Wingman",
        "Config": "wingman.cfg",
        "DefaultMap": "de_memento",
        "MapGroups": [
          "mg_active",
          "mg_comp"
        ],
        "InVotes": true,
        "InRotation": true
      }
    ]
  },
  "Store": {
    "VipFlag": "@css/vip",
    "MissionCredits": {
      "Enabled": false,
      "Easy": 50,
      "Medium": 100,
      "Hard": 200,
      "Weekly": 500
    }
  },
  "Panel": {
    "Enabled": false,
    "Url": "wss://agent.example.com/agent",
    "ServerName": "Production",
    "SecretsFile": "panel-secrets.json",
    "Console": false,
    "PublicAddress": "",
    "PluginData": true,
    "DatabaseTls": false,
    "SkinPicker": true,
    "Store": true,
    "Countries": true,
    "Allow": [ "all" ]
  }
}
```
</details>

# General Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Version             | Config version. GameModeManager won't load a config older than version 12. On load, it adds settings from newer versions with their defaults and sets this to the current version, keeping the previous file as `GameModeManager.json.v<old version>.bak` (the updated file has no comments). Values already set are never changed. |
| WorkshopAddon       | Workshop IDs (comma separated) of the addons with the menu files, added to MultiAddonManager's list. Empty = you load them yourself. To change how the menus look, see [Workshop Addon](Workshop-Addon). |

# Map Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Delay               | Map change delay in seconds, counted down on screen. A change GG1MapChooser makes (rotation, a map of the current mode) takes at least 5. |
| Default             | Default map on server start (i.e. de_dust2).                                                                                              |

# Map Chooser Settings
These settings control how GameModeManager works with [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser).

| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| GeneratePools       | Writes one GG1MapChooser map pool per mode, from its map groups, to `cfg/GGMCmaps.tuning.json`, and the current mode's to `cfg/GGMCmaps.json`, which GG1MapChooser reads. Set a map's weight and player limits in `GGMCmaps.tuning.json`: they're kept when the pools are written again.                                                      |
| TriggerSecondsBeforeEnd | Time-limited modes: starts the end-of-map vote this many seconds before the end.                                                      |
| TriggerKillsBeforeEnd | Arms race: starts the end-of-map vote when the leader has this many kills.                                                              |
| Rtv                 | Lets players use `!rtv` and `!nominate`. Added in 2.1.0. Off doesn't affect end-of-map votes or rotations.                               |
| ModesInVotes        | Offers one random other mode in votes and `!nominate`, reshuffled every map.                                                              |
| NextMapMessages     | GameModeManager announces the next map or mode as a notification and a chat line, with its display name, instead of GG1MapChooser's center message and chat line. GG1MapChooser's `!nextmap` reply is unchanged. Added in config version 16. |

# Vote Settings
These settings are for player votes (`!changemap`, `!changemode`, `!changesetting`).

| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Enables player votes.                                                                                                                     |
| GameModes           | Enables game mode votes.                                                                                                                  |
| GameSettings        | Enables game setting votes.                                                                                                               |
| Style               | `menu` = PanoramaMenu Yes/No menu, `native` = the game's F1/F2 vote panel for map and mode votes (it only shows its own texts, so it asks "Change current level to …?"). Setting votes use the menu, unless NativeTitleToken is set. |
| Percentage          | Percent of eligible players that must vote yes.                                                                                           |
| Duration            | Vote duration in seconds.                                                                                                                 |
| MinPlayers          | Minimum eligible players to start a vote.                                                                                                 |
| Cooldown            | Seconds before the same player can start another vote.                                                                                    |
| AllowSpectators     | Lets spectators vote, and counts them towards the percentage.                                                                             |
| AllowInWarmup       | Allows votes during warmup.                                                                                                               |
| NativeTitleToken    | Puts setting votes on the F1/F2 panel with their own question: set it to `#SFUI_vote_panorama_vote_default`. Empty = setting votes use the menu. Map and mode votes always use the game's own "Change current level to X?", so they work for every player. Needs the file below on every player's PC. |
| NativeQuestions     | `true` puts `!vote` questions on the F1/F2 panel too, when NativeTitleToken is set. `false` (default) keeps them on the menu.            |

**Custom vote panel text needs a file on every player's PC.** The game looks the panel's text up on each player's computer, not on the server, and it opens no panel at all for a text it doesn't know. With `NativeTitleToken` set:

1. Every player downloads [`platform_english.txt`](https://github.com/nickj609/GameModeManager/blob/main/bundle/csgo/resource/platform_english.txt) (the same file GG1MapChooser ships in `Resources/`) to `Steam\steamapps\common\Counter-Strike Global Offensive\game\csgo\resource\` on their PC. If a `platform_english.txt` is already there, add the `SFUI_vote_panorama_vote_*` lines to it.
2. They restart CS2. The game reads the file only at startup.

A player without the file sees no panel for setting votes or questions and can't vote on them (map and mode votes still show), and Steam's "Verify integrity of game files" can remove it. The menu addon (`tools/build-menu-addon.ps1`) also carries the file, but the game may read it only at startup, before the addon loads, so don't count on that. Keep `NativeTitleToken` empty on public servers.

# Admin Panel Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Adds a **Manage game** section to CS2-SimpleAdmin's menu when it's installed.                                                             |
| CommandMenus        | What `!maps`, `!modes`, `!settings` and `!warmup` open. `"default"`: GameModeManager's own menus. `"admin"`: the same pages in CS2-SimpleAdmin's admin panel, so admin tools always look like it. Falls back to `"default"` when SimpleAdmin or the Manage game section isn't loaded. Added in config version 15. |

# Notification Settings
Messages meant for one player also show as a PanoramaMenuManager notification, in the player's language. Added in config version 15:
- **The player's own action:** language set, vote cast (on the menu: the game's F1/F2 panel shows it itself), why a vote can't start, map not in the pool.
- **What they asked for:** current map and mode, and, from the `!game` menu, the time, rounds or wins left and the next map (a warning when there's no limit or no next map yet).
- **An admin's own change:** map, mode, setting, rotation option or warmup. Everyone still sees the change announced in chat.

Messages to everyone stay in chat.

| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Shows the notification. Needs `"Notifications": true` in `MenuManagerCore.json`; players can turn them off in `!menu`.                    |
| Chat                | Also prints the message in chat. PanoramaMenuManager can't tell GameModeManager when a notification wasn't shown, so keep this on unless every player sees them. |

# Game Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Enables custom game settings.                                                                                                             |
| Folder              | Default settings folder within `/csgo/cfg/`. If it isn't there, GameModeManager makes it, empty, and logs a warning.                      |
| Hidden              | Settings left out, by name or by file name without `enable_`/`disable_`, like `[ "surf", "course" ]`: cfgs in the settings folder that are really modes. |

# Action Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Enables `!actions` and the admin panel's Actions page. Added in config version 17.                                                      |
| Folder              | Actions folder within `/csgo/cfg/`. Each cfg in it is an action, and each subfolder a group of them. See the FAQ, "How do I add actions?" |
| Rounds              | Adds a Rounds page to the Actions menus, with **Pause match**, **CT timeout**, **T timeout**, **Freeze players**, **Replay this round**, **Replay last round** and **Go back to round**. The FAQ, "How do I add actions?", says what each row does. Replaying and going back need the game's round backups (`mp_backup_round_auto 1`). They restore the round, both scores and every player's money, and the game pauses the match after. During a live MatchZy match, pausing and going back use MatchZy's commands, and the timeouts are one greyed-out "Timeouts with .tac" row. Added in config version 17. |
| RoundsPermission    | The flag the Rounds page needs. Default `@css/generic`. On the web panel, `Rounds: false` stops only replaying and going back: leave `rounds` out of `Panel.Allow` to stop pausing and timeouts there too.                                                                                 |

# Command Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Maps                | Enables or disables the !maps admin command.                                                                                              |
| Mode                | Enables or disables the !mode admin command.                                                                                              |
| Modes               | Enables or disables the !modes admin command.                                                                                             |
| TimeLimit           | Enables or disables the !timelimit admin command.                                                                                         |

# Warmup Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Enables or disables warmup.                                                                                                               |
| Time                | Warmup length in seconds. 0 = whatever `mp_warmuptime` is.                                                                                |
| PerMap              | `true` forgets a scheduled warmup once it has run, so each map or mode cfg schedules its own (`css_warmupmode`). `false` keeps it for the maps and modes after it, except Arms Race, which has none. |
| MinPlayers          | Warmup waits for this many players on a team. Until then the game's own warmup countdown is paused (`mp_warmup_pausetimer`), and carries on once they're there. `0` = it doesn't wait. A mode or map cfg can set its own with `css_warmup_minplayers <n>`. Added in config version 17. |
| Ready               | Ready-up: players type `!ready` (and `!unready`), the countdown stays paused, and the warmup ends once `ReadyPercent` of the players on a team are ready. A mode or map cfg can turn it on or off with `css_warmup_ready <true\|false> [percent]`. Added in config version 17. |
| ReadyPercent        | Share of players who must be ready, from 1 to 100 (another value uses 100). Default 100.                                                  |
| Default             | Default warmup mode. `"Random"` picks a different one each time a warmup starts.                                                          |
| List                | Warmup modes with their names. Every other cfg in `cfg/warmup/` is a warmup mode too, named by its `// name: ...` header (else its file name), so a new warmup only needs its cfg. |

# Rotation Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Enables rotations. When off, GameModeManager leaves the map alone at the end of a match.                                                  |
| WhenServerEmpty     | Changes the map while the server is empty. Keeps an empty server awake (`sv_hibernate_when_empty 0`) while it's on.                                                                                                         |
| CustomTimeLimit     | Seconds between rotations while the server is empty (WhenServerEmpty). Counted from when the last player leaves. Must be above 0: 0 or less uses 600.                               |
| ModeRotation        | Enables game mode rotation. Turned off at load if ModeSchedules is on, because the schedule wins.                                         |
| ModeInterval        | Changes game mode every x map rotations. (If ModeRotation is enabled)                                                                     |
| ModeVote            | What happens on the map that ends with a mode change. `"random"`: no map vote, and a random mode at the end, unless an admin picked the next map or mode (after a map, the random mode comes one map later). `"vote"`: every vote on that map (end of map, `!rtv`, `!nominate`) lists only the modes in rotation, and the winner is the next mode (a random one when nobody votes). Players are told when the match starts. Added in config version 16. |
| CountSkippedMaps    | Maps left early (RTV, an admin's map change) count toward ModeInterval too, so "every 4 maps" means any 4 maps. Off: only maps played to the end count. An early change to another mode on the map that was due counts either way, so the mode doesn't change twice. Added in config version 16. |
| RecentModes         | Random mode picks (rotation, `!mode random`), the mode put in map votes and mode votes skip the last this many modes played before the current one, when others are left. `0` = only the current one is skipped. Added in config version 17. |
| ModeSchedules       | Enables mode schedules. Wins over ModeRotation. The server's clock is checked every 30 seconds and when the first player joins, so a time that passes while an empty server hibernates still applies. With people mid-match the mode starts next map; an empty server, the first player to join or a warmup changes now. |
| Schedule            | Schedule for mode rotations (24-hr format in the server's local time)                                                                                    |

# Game Mode Settings
| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- | 
| Default             | Default mode on server start (i.e. deathmatch).                                                                                           | 
| MapGroupFile        | Map groups file name in `/csgo/`. The file must be in [VDF Format](https://developer.valvesoftware.com/wiki/VDF). GameModeManager builds its modes from it, so it doesn't load without it. | 
| List                | The modes on your server. Each has a Name, Config, DefaultMap and MapGroups, plus the settings below.                                 |
| InVotes             | A mode's setting. `false` keeps it out of votes, `!nominate`, `!changemode` and random picks. Admins can still choose it. Added in 2.1.0. |
| InRotation          | A mode's setting. `false` keeps it out of mode rotation. Schedules can still use it. Added in 2.1.0.                                      |
| MinPlayers          | A mode's setting, off by default. Player votes (`!changemode`, map votes with a mode in them) and `!nominate` only offer the mode with at least this many players (bots and spectating HLTV don't count). Player menus show it greyed out with the players it's for. `0` = no limit. Random picks (rotation, `!mode random`) prefer modes that fit, and take any mode when none does. Choosing a mode by name in admin commands and menus, and rotation's mode vote, ignore it. Added in config version 17. |
| MaxPlayers          | A mode's setting: the same, with at most this many players. `0` = no limit. Added in config version 17. |

> [!CAUTION]
> - All configuration files must be within `/csgo/cfg/`.
> - Your mode config files must use `css_gamemode` to cycle the game mode for the plugin.

# MOTD and Rules Pages
[MOTDManager](https://github.com/nickj609/MOTDManager) shows your own pages in the game, like the old MOTD window: a welcome message, your server's rules, or anything else. It's an optional plugin of its own, not in GameModeManager's zip, and there's nothing to set here. With both installed:
- **`!game`** has a row for each page, with its first command.
- **Text for one mode:** a heading like `## Timer commands [Surf, Bhop]` in a page only shows in those modes. MOTDManager follows GameModeManager's modes on its own, so use the names from `GameModes.List`.
- **Workshop addon:** MOTDManager has its own, `3863923166`. Add it to MultiAddonManager, as MOTDManager's README says. GameModeManager's (`3831211166`) only has the menus.

To customize it, change the pages' text in the `.md` files, and the colors, commands and when they open in `MOTDManager.json`, both in `configs/plugins/MOTDManager/`. MOTDManager's README and wiki explain them. Your own banner needs your own copy of MOTDManager's addon: see [its guide](https://github.com/nickj609/MOTDManager/wiki/Workshop-Addon).

# Store Settings
Extras for [cs2-store](https://github.com/schwarper/cs2-store). They work with or without the web panel.

| Setting                  | Description |
| ------------------------ | ----------- |
| VipFlag                  | Who can buy VIP-only items, besides admins and players with VIP in [VIPCore](https://github.com/partiusfabaa/cs2-VIPCore). Empty: only those two. |
| MissionCredits.Enabled   | Missions finished in K4-System also give store credits. Rank points stay as they are. Needs K4-System 8 on MySQL or MariaDB. The web panel's Store shows these amounts, with cs2-store's own rates from its `config.toml`. |
| MissionCredits.Easy, Medium, Hard, Weekly | Credits for each mission. `0`: none. |

For a VIP-only item, add `"viponly": "true"` to the item in `cs2-store.json` (the item, not its category). VIPs pay its price; others can't buy it. In game, cs2-store sells it to anyone, so GameModeManager takes it back and refunds it in full. Items that are used up when bought (health, weapons ...) can't be taken back: GameModeManager logs a warning the first time someone who isn't a VIP buys one. Put those in a category with cs2-store's own `flag` (like `@css/vip`), which only those players see. If cs2-store won't take an item back, GameModeManager unequips it and logs who has it. To give VIPs an item for free instead, use cs2-store's own `flag` on the item.

Mission credits are paid within a minute, or the next time the player joins (up to 14 days later). They count by the day: missions from before you turned this on, or from days it was off, aren't paid. That goes for each amount too: `0` is off. A weekly mission is paid when it was on at any time that week. Servers that share cs2-store's database pay each mission once: GameModeManager keeps the paid ones and the days in its own `gmm_mission_credits` table there.

# Panel Settings
The optional [GameModeManager web panel](https://github.com/nickj609/GameModeManager-WebPanel): everything the in-game admin menus do, from a browser. It's a separate program; this server connects out to it over a WebSocket (through a Cloudflare Tunnel), so the game host opens no port. Off by default. Added in config version 18.

| Setting             | Description                                                                                                                               |
| ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Enabled             | Connects to the panel, once the server has restarted or `css_plugins reload GameModeManager` has run: the config is read as the plugin loads, not on a map change.                                                                                                                    |
| Url                 | The panel's address with `/agent` at the end, like `wss://panel.example.com/agent`. `ws://` (not encrypted) only works with a panel in Development mode, on this computer or a private network address: a panel you installed answers `wss://` only.                                                                          |
| ServerName          | Shown in the panel's log. The token decides which server this is in the panel.                                                            |
| SecretsFile         | A file next to `GameModeManager.json` with `Token` (from `gmmpanel token new <server>`), and, only if Cloudflare Access is in front of the panel's address, `AccessClientId` and `AccessClientSecret` (the Access service token). **Keep it out of git**: it's never written into this file. |
| Console             | Lets panel admins, and staff with `@css/rcon` on this server, send console commands. GameModeManager runs them through this server's own RCON, so their output shows in the panel. RCON is never reached from outside. Off by default: to turn it on, set this to `true`, add `-usercon` to the server's launch options and set an `rcon_password` (in `server.cfg`), then restart the server. It used to be on by default: a config that already has this setting keeps its value. |
| PublicAddress       | The `ip:port` players connect to, for the panel's **Connect** buttons (`steam://connect`). Empty: `net_public_adr`, or the `ip` ConVar with `hostport` when that's a public address. A hosted server usually needs this set. |
| PluginData          | The panel's **Moderation** page. GameModeManager reads CS2-SimpleAdmin's bans, mutes and warnings from its own database, with the settings in its own config (MySQL or MariaDB). Read only, fixed queries; bans and mutes change through SimpleAdmin's own console commands. It also says which server issued each ban (SimpleAdmin's `ip:port` for it, never its RCON password), so the panel sends an appeal to that server's staff. With [VIPCore](https://github.com/partiusfabaa/cs2-VIPCore) loaded it also reads its VIPs, and adds, changes and removes them through VIPCore's commands; switch **VIP** on in the panel (Site settings → Features). With K4-System 8 on MySQL or MariaDB it reads ranks and missions (**Ranks & missions** in Features). The panel never sees a database password. |
| DatabaseTls         | Only reads that database over an encrypted connection, and refuses one that doesn't offer it. `false`: encrypted when the database offers it. Turn it on when the database isn't on this server's own network. |
| SkinPicker          | The panel's **Skins** page, where signed-in players pick their own [WeaponPaints](https://github.com/Nereziel/cs2-WeaponPaints) skins, knife, gloves, stickers, charms, agents, music kits and pins. Needs `PluginData`, WeaponPaints loaded with its MySQL or MariaDB database, and **Skins** switched on in the panel (Site settings → Features; off by default). `false`: never on this server, whatever the panel says. It's the one thing GameModeManager writes to another plugin's database: only the signed-in player's own rows. **Valve bans the login tokens (GSLT) of servers that show items players don't own: use it at your own risk.** |
| Store               | The panel's **Store** page, where signed-in players use their own [cs2-store](https://github.com/schwarper/cs2-store) credits and items. Needs `PluginData`, cs2-store loaded with its database, and **Store** switched on in the panel (Site settings → Features; off by default). `false`: never on this server. Buying, equipping and selling go through the store's own API, for players who are on the server. |
| Countries           | The panel's **Player countries**: each player's country, looked up on this server from their IP in [DB-IP](https://db-ip.com)'s free database (CC BY 4.0). GameModeManager downloads it to its `data` folder and refreshes it when it's a month old (at the next server start). Only the two-letter country code goes to the panel; IP addresses never leave the server. The panel can also hide it under Site settings → Features. |
| Allow               | What the panel may do on this server, on top of each admin's own flags. `["all"]` (the default): everything. Or a list of groups, like `["maps", "settings", "actions", "rounds"]`; the panel's other commands are refused with "This server's Panel.Allow leaves out ..." and logged. The panel gets the list when the server connects, and turns off what it leaves out, with that reason on hover. The status, chat log and roles (`whois`) always go. It limits what a panel that has a bug or was broken into can do here: keep `plugins`, `moderation` and `console` out unless you use them. It doesn't help with a leaked server token, which lets someone pose as this server: [make a new one](https://github.com/nickj609/GameModeManager/blob/main/SECURITY.md#web-panel). Groups below. |

| Group      | Panel commands                                                                                                   |
| ---------- | ---------------------------------------------------------------------------------------------------------------- |
| maps       | Change and set the next mode or map, random mode or map, start a vote                                             |
| settings   | Turn settings on or off, set value settings                                                                      |
| actions    | Run actions                                                                                                      |
| warmup     | Start, schedule and end warmup                                                                                   |
| rounds     | Pause, unpause, timeouts, replay or restore a round, freeze players, end round, restart match                    |
| rotation   | The Rotation page and its saves to this file                                                                     |
| matchzy    | MatchZy's commands                                                                                               |
| server     | Hostname and team names                                                                                          |
| plugins    | Load, unload and reload plugins                                                                                  |
| moderation | Bans, mutes, warnings, admins and groups (CS2-SimpleAdmin), VIPs (VIPCore), kick and message a player            |
| console    | The console (also needs `Console`)                                                                               |
| lists      | Read the Moderation page's lists, ranks and VIPs, and this server's players and admins                           |
| skins      | Players' own WeaponPaints skins (also needs `SkinPicker`)                                                       |
| store      | Players' own cs2-store credits and items (also needs `Store`)                                                    |

> [!NOTE]
> An empty CS2 server goes to sleep. The panel still shows it and its commands still run: one that changes the game wakes the server for 3 minutes. A command the game can't get to within 12 seconds isn't run at all, and the panel says so.
>
> Every command from the panel is logged as `[Panel] <admin> (<SteamID>): <command>`, and players see the same chat lines as when an admin uses the in-game menus. Admin and player names reach the panel and the log without control characters.
>
> The panel shows how each mode is set up, like the rounds, friendly fire and starting weapons. GameModeManager reads them from the cfgs a map in that mode runs, without running them: the mode's cfg, `server.cfg`, the game's own `gamemode_*.cfg` and the mode's `_settings.cfg`, in that order, with every cfg those run, and MatchZy's when the mode loads it. The last one to set a rule counts, so set it in `_settings.cfg`. They're read again at each map start. What a plugin changes by itself isn't shown.
