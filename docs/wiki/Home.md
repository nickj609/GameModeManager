> [!IMPORTANT]
> If this is your first time setting up a modded server, I highly suggest checking out the [CS2-Modded-Server Repo by Kus](https://github.com/kus/cs2-modded-server). It's a great resource for understanding how to set up custom game modes, which aren't included with this plugin. Additionally, it includes a preconfigured version of this plugin for beginners.

# Getting Started
To get started, make sure all of the following prerequisites are met:

- All of your mode config files are located in `/csgo/cfg/`.
- [Metamod:Source](https://github.com/alliedmodders/metamod-source/) 2.0 and [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) **1.0.378 or newer** (the with-runtime build) are installed.
- [MultiAddonManager](https://github.com/Source2ZE/MultiAddonManager) is installed and turned on. It sends players the menus' Workshop addon.
- Your `gamemodes_server.txt` or custom map group file is in [VDF Format](https://developer.valvesoftware.com/wiki/VDF) and contains a list of map groups.
   
## Installation
1. Copy the release zip's `addons` and `cfg` folders to `/csgo/`. Files with the same names are replaced, like cfgs you already have in `cfg/settings/`: back them up first.
2. Update each game mode configuration file (i.e. comp.cfg) to include `css_gamemode <mode>`.
3. Restart the server fully: a plugin reload doesn't load what's in `shared/`.
4. Set up `GameModeManager.json`, which that start made. Restart, or run `css_plugins reload GameModeManager`, after changing it.
5. Run `css_gmm_status` in the server console. It shows anything that's missing.

For more information regarding the configuration of this plugin, see [Configuration](https://github.com/nickj609/GameModeManager/wiki/Configuration), [Languages](https://github.com/nickj609/GameModeManager/wiki/Languages), and [Shared API](https://github.com/nickj609/GameModeManager/wiki/Shared-API). To change the menus' colors, icons or map pictures, see [Workshop Addon](https://github.com/nickj609/GameModeManager/wiki/Workshop-Addon). Updating from an older version, or using the web panel? See [Upgrading](https://github.com/nickj609/GameModeManager/wiki/Upgrading).

# Need Help?
If you have a question, check out our [FAQ](https://github.com/nickj609/GameModeManager/wiki/FAQ-(Frequently-Asked-Questions)) and if you still need help, [create a new issue](https://github.com/nickj609/GameModeManager/issues/new/choose). 