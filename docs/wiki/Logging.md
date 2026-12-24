>[!WARNING]
> Due to the need to parse map groups and settings, you may have difficulties initially configuring the plugin, especially if your **map group file** is not configured properly. All logs associated with this plugin can be found in the below location.
> 
> `csgo/addons/counterstrikesharp/logs`

# Example Log

```log
2024-06-08 22:59:32.827 +00:00 [WARN] plugin:GameModeManager Skipping random_setting.cfg because its missing the correct prefix.
2024-06-08 23:05:24.421 +00:00 [INFO] plugin:GameModeManager Current mode is Deathmatch.
2024-06-08 23:05:24.421 +00:00 [INFO] plugin:GameModeManager New mode is Casual.
2024-11-17 23:05:24.532 +00:00 [INFO] plugin:GameModeManager Warmup mode enabled.
2024-06-08 24:15:47.044 +00:00 [INFO] plugin:GameModeManager Game has ended. Picking random map from current mode...
```

# Common Error Messages

| Error/Warning Message                                              | Description                                                                                                              |
| -------------------------------------------------------------------| ------------------------------------------------------------------------------------------------------------------------ | 
| `Cannot Find`                                                      | Cannot locate a map group, map or mode named in `GameModeManager.json` config.                                         | 
| `Can't find the map group file`                                    | The map group file in `GameModes.MapGroupFile` isn't in `/csgo/`, so the plugin doesn't load. Add it, or point `MapGroupFile` at yours. | 
| `The settings folder ... wasn't there, so it was made`             | `Settings.Folder` wasn't in `/csgo/cfg/`, so it was made, empty. Put your settings' cfgs in it, or point `Folder` at theirs. | 
| `Incomplete VDF data`                                              | Your `gamemodes_server.txt` file is not formatted properly in [VDF Format](https://developer.valvesoftware.com/wiki/VDF).| 
| `Your config file is too old`                                      | Please backup and remove it from `addons/counterstrikesharp/configs/plugins/GameModeManager` to recreate it.             |
| `The mapgroup property doesn't exist`                              | The "mapgroup" property cannot be found in your `gamemodes_server.txt` file.                                             | 
| `Mapgroup found, but the 'maps' property is missing or incomplete` | The "maps" property cannot be found in your `gamemodes_server.txt` file for one of your map groups.                      | 
| `css_gamemode "<name>" isn't a mode in GameModes.List`           | A mode cfg names a mode the list doesn't have (Kus's `awp.cfg` says "Awp Only", the default list "Awp"), so the current mode doesn't change: its maps, votes and rotation stay the old mode's. Use the same name in both. Said once per name. |
| `<plugin> <version>: <member> is missing, so <feature> is off`     | An update of that plugin (GG1MapChooser, its vote panel bridge, CS2-SimpleAdmin, PMM_SimpleAdmin, cs2-store, VIPCore, MatchZy) or of CounterStrikeSharp changed something GameModeManager uses. It's checked once, at load: only the feature named is off, and the rest works. `css_gmm_status` shows it too. Update GameModeManager, or keep that plugin's older version until it does. |
