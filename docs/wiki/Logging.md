>[!WARNING]
> Due to the need to parse map groups and settings, you may have difficulties initially configuring the plugin, especially if your **map group file** is not configured properly. All logs associated with this plugin can be found in the below location.
> 
> `csgo/addons/counterstrikesharp/logs`

# Example Log

```log
2026-12-24 18:02:11.204 +00:00 [INFO] plugin:GameModeManager Actions: 12 loaded from actions
2026-12-24 18:02:11.861 +00:00 [INFO] plugin:GameModeManager GG1MapChooser pool set to Casual
2026-12-24 18:02:12.040 +00:00 [INFO] plugin:GameModeManager Added Workshop addon 3831211166 to MultiAddonManager
2026-12-24 18:05:24.421 +00:00 [WARN] plugin:GameModeManager Cannot find default map de_example in maps list for mode Casual.
2026-12-24 18:27:47.044 +00:00 [INFO] plugin:GameModeManager Starting GG1MapChooser end-of-map vote
```

# Common Error Messages

| Error/Warning Message                                              | Description                                                                                                              |
| -------------------------------------------------------------------| ------------------------------------------------------------------------------------------------------------------------ | 
| `Cannot find`                                                      | Cannot locate a map group, map or mode named in `GameModeManager.json` config.                                         | 
| `Can't find the map group file`                                    | The map group file in `GameModes.MapGroupFile` isn't in `/csgo/`, so the plugin doesn't load. Add it, or point `MapGroupFile` at yours. | 
| `The settings folder ... wasn't there, so it was made`             | `Settings.Folder` wasn't in `/csgo/cfg/`, so it was made, empty. Put your settings' cfgs in it, or point `Folder` at theirs. | 
| `Can't read the map group file`                                    | `gamemodes_server.txt` isn't valid [VDF](https://developer.valvesoftware.com/wiki/VDF). The message names the line: look for a missing quote or brace near your last change. The plugin doesn't load until it's fixed. |
| `Your config file is too old`                                      | Please backup and remove it from `addons/counterstrikesharp/configs/plugins/GameModeManager` to recreate it.             |
| `'mapgroups' property not found in VDF file`                       | `gamemodes_server.txt` has no "mapgroups" block, so no mode has maps. |
| `<setting> in GameModeManager.json is null`                        | That setting has no value. Give it one, or take the line out to use the default. |
| `GGMCmaps.tuning.json is left as it is`                            | That file has a typo, so its weights and player limits aren't used until it's fixed. Nothing in it is lost. |
| `[Panel] ...`                                                     | The web panel's link. Each line says what to do, like a token the panel doesn't know. |
| `Mapgroup '<name>' found, but the 'maps' property is missing or incomplete` | The "maps" property cannot be found in your `gamemodes_server.txt` file for one of your map groups.                      | 
| `css_gamemode "<name>" isn't a mode in GameModes.List`           | A mode cfg names a mode the list doesn't have (Kus's `awp.cfg` says "Awp Only", the default list "Awp"), so the current mode doesn't change: its maps, votes and rotation stay the old mode's. Use the same name in both. Said once per name. |
| `<plugin> <version>: <member> is missing, so <feature> is off`     | An update of that plugin (GG1MapChooser, its vote panel bridge, CS2-SimpleAdmin, PMM_SimpleAdmin, cs2-store, VIPCore, MatchZy) or of CounterStrikeSharp changed something GameModeManager uses. It's checked once, at load: only the feature named is off, and the rest works. `css_gmm_status` shows it too. Update GameModeManager, or keep that plugin's older version until it does. |
