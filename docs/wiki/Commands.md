GameModeManager has several server-side and client-side commands available.

> [!NOTE]
> Some commands listed below might be disabled according to your [Configuration](https://github.com/nickj609/GameModeManager/wiki/Configuration) settings.
>


# Server Commands
The commands below can be run by the server, such as within your mode configuration files. 

| Command                                       | Description                                                                                              |
| :-------------------------------------------- | :------------------------------------------------------------------------------------------------------- |
| css_gamemode <mode>                           | Sets the current mode.                                                                                   |
| css_warmupmode <mode>                         | Schedules and sets the game mode to be used during the warmup period. `none` turns warmup off for this map or mode, and `random` picks a different warmup each time. Put it in a mode's or map's cfg.                                    |
| css_warmup_minplayers <n> | For a mode's or map's cfg: warmup waits for this many players (see `Warmup.MinPlayers`). |
| css_replace_bots | For a setting's cfg: kicks the bots and adds the same number back (`bot_kick` alone sets `bot_quota` to 0), so settings that only apply to new bots, like `bot_difficulty`, apply to all of them. |
| css_warmup_ready <true\|false> [percent] | For a mode's or map's cfg: ready-up in warmup on or off (see `Warmup.Ready`). |
| css_endwarmup                                 | Ends the custom warmup mode, transitioning to the scheduled or default game mode. From the server console, or an admin's `!endwarmup`. |
| css_startwarmup <mode>                        | Immediately starts a custom warmup mode with the specified mode. From the server console, or an admin's `!startwarmup`. |
| css_timelimit <true\|false> <seconds>         | Enables or disables a time limit for the map. Optionally, you can specify the time limit in seconds (above 0). Without it, the time left on `mp_timelimit` is used, so that can't be 0. |
| css_mapvote_auto <true\|false>                | Turns the automatic end-of-map vote on or off for the current mode.                                      |
| css_mapvote_extend <true\|false>              | Offers "extend map" in map votes or not for the current mode.                                            |
| css_mapvote_rtv <true\|false>                 | Turns `!rtv` and `!nominate` on or off for the current mode. Put it in the mode's `<mode>_settings.cfg`. A new mode starts with it on. Added in 2.1.0. |
| css_rtv_end_of_map_vote <true\|false>         | Same as css_mapvote_auto, for mode configs written for 1.0.x.                                            |
| css_rtv_extend <true\|false>                  | Same as css_mapvote_extend, for mode configs written for 1.0.x.                                          |
| css_rtv_start_vote                            | Starts the end-of-map vote.                                                                              |
| css_store_hidelegs <true\|false> | For a mode's `<mode>_settings.cfg`: players wearing an agent from cs2-store don't see their own legs in this mode, from their next spawn. For surf, where the store undoes SharpTimer's hidden legs. A new mode starts with it off. Added in 2.7.0. |
| css_gmm_status                                | Shows what GameModeManager found on the server: plugins, map list, Workshop addon and settings. Include it in bug reports. Added in 2.1.0. |
	
# Admin Commands
`!maps`, `!mode` and `!modes` need _@css/changemap_ permissions, and `!vote` needs _@css/generic_. `!matchzy` is for everyone, apart from its Match controls (_@css/config_). The others need _@css/cvar_.

| Command                                   | Description                                                                                                            |
| :---------------------------------------- | :--------------------------------------------------------------------------------------------------------------------- |
| !maps                                     | Displays an admin menu to change to one of the current mode's maps or start a map vote.                                |
| !modes                                    | Displays an admin menu to change the game mode or start a vote on one.                                                 |
| !settings                                 | Displays an admin menu of custom game settings, each shown as on or off: pick one to turn it the other way, or start a vote on that.                              |
| !mode <mode name> [map]                   | Changes the game mode to the mode specified. For example, for **mg_surf** you would do **!mode surf**. Add a map from that mode's list to start on it, like **!mode surf surf_beginner**. |
| !warmup                                   | Displays an admin menu to start, schedule or end warmup.                                                               |
| !matchzy                                  | While MatchZy is loaded: Match (your ready, pause, timeouts, coach), Practice tools (in practice), and Match controls for admins with `@css/config`. |
| !timelimit <true\|false> <seconds>        | Sets the time limit for the current map.                                                                               |
| !setting <enable\|disable> <setting name> | Turns a custom game setting on or off. For example, for **enable_movement_unlock.cfg** you would do **!setting enable movement_unlock**. |
| !setting set <setting name> <value> | Sets a value setting, like **!setting set "Round time" "5 minutes"**. See the FAQ, "How do I add custom settings?" |
| !vote "<question>" [answers] | With CS2-SimpleAdmin: asks everyone a question. With two or more answers they pick one, like **!vote "Best map?" Mirage Inferno**, and without it's yes or no. Needs `@css/generic` and `Votes.Enabled`. |

To change to any map by name, use an admin plugin like [CS2-SimpleAdmin](https://github.com/daffyyyy/CS2-SimpleAdmin)'s `!map`, or GG1MapChooser's `ggmap`.

With CS2-SimpleAdmin installed, its admin menu also has a **Manage game** section. Its **Rotation** page turns map rotation, mode rotation, and RTV and nominate on or off until the server restarts.

# Player Commands
Player commands are commands that standard players with no administrative rights can use. 

| Command        | Description                                                                                  |
| :------------- | :------------------------------------------------------------------------------------------- |
| !game          | Displays a menu of player commands. Includes Mode Commands, the chat commands this mode adds, and Language, to pick the language every plugin shows you in (like !lang). |
| !menu          | Chooses your menu style.                                                                     |
| !currentmap    | Displays the current map.                                                                    |
| !motd, !rules, !agree | Shows your own pages, and agrees to them. From [MOTDManager](https://github.com/nickj609/MOTDManager), an optional plugin, where you choose the commands. |
| !currentmode   | Displays the current game mode.                                                              |
| !changemap     | Displays a menu of the current mode's maps. Picking one starts a yes/no vote to change to it. Off by default (`Votes.Enabled`). |
| !changemode    | Displays a menu of modes. Picking one starts a yes/no vote to change to it. Off by default (`Votes.Enabled` and `Votes.GameModes`). |
| !changesetting | Displays a menu of settings, each shown as on or off. Pick one to start a vote on turning it the other way. Off by default (`Votes.Enabled` and `Votes.GameSettings`). |
| !ready / !unready | In a warmup with ready-up (`Warmup.Ready`): says you're ready, or not any more. The warmup ends once enough players are. |
| !actions | Menu of actions: replaying a round, and the cfgs in `cfg/actions/`, like adding a bot. Admins run them; players see only the ones they can run or vote on. |

**Mode Commands** in `!game` lists the chat commands of the plugins the current mode's cfgs load with `css_plugins load`, like SharpTimer's in a surf mode. It isn't there in a mode without any, and plugins that are always on aren't in it. Picking one runs it, as if you had typed it in your console. Commands you don't have the permission for, and ones that need more than their name, are left out, and MatchZy's are one row, `!matchzy`.

These come from [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser), which is included with GameModeManager:

| Command        | Description                                                                                  |
| :------------- | :------------------------------------------------------------------------------------------- |
| !rtv           | Rocks the vote! `MapChooser.Rtv` turns this and `!nominate` off.                                           |
| !nominate      | Nominates a map or game mode for the next vote.                                              |
| !nextmap       | Displays the next map.                                                                       |
| !timeleft      | Displays the time left in the current map.                                                   |

During a MatchZy series, `!rtv`, `!nominate` and votes on maps and modes say they aren't available, because MatchZy picks the series' maps.
