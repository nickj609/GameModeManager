// Included libraries
using CounterStrikeSharp.API;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Timers;

// Declare namespace
namespace GameModeManager.Modes
{
    // Define class
    public class ModeManager : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private PluginState _pluginState;
        private MapGroupManager _mapGroupManager;
        private ILogger<ModeManager> _logger;
        private Config _config = new Config();

        // Define class constructor
        public ModeManager(PluginState pluginState, MapGroupManager mapGroupManager, ILogger<ModeManager> logger)
        {
            _mapGroupManager = mapGroupManager;
            _logger = logger;
            _pluginState = pluginState;
        }

        // Define class methods
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Loaded mid-map, this map's settings cfg ran when it started, and a restart would end the match being played
        public void OnMapStart(string map)
        {
            IMode _mode = _pluginState.Game.CurrentMode;
            if (_pluginState.ResumingMap)
            {
                RoundStartHook.Resume(_mode);
                return;
            }

            _plugin?.AddTimer(.5f, () =>
            {
                Server.ExecuteCommand($"exec {RoundStartHook.SettingsConfig(_mode)}");
                RoundStartHook.Reset(_mode);
                Server.ExecuteCommand("mp_restartgame 1");
            }, TimerFlags.STOP_ON_MAPCHANGE);
        }

        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;

            // The modes are built from the map groups: load them now if MapGroupManager hasn't yet
            _mapGroupManager.Load();

            foreach (ModeEntry _mode in _config.GameModes.List)
            {
                HashSet<IMapGroup> mapGroups = new HashSet<IMapGroup>();

                foreach (string _mapGroup in _mode.MapGroups)
                {
                    if (_pluginState.Game.MapGroups.TryGetValue(_mapGroup, out IMapGroup? mapGroup))
                        mapGroups.Add(mapGroup);
                    else
                        _logger.LogError($"Cannot find {_mapGroup} in map group list.");
                }

                IMode? gameMode;

                if (mapGroups.Count > 0)
                {
                    if (_mode.DefaultMap != null)
                    {
                        if (long.TryParse(_mode.DefaultMap, out long workshopId) && _pluginState.Game.MapsByWorkshopId.TryGetValue(workshopId, out IMap? workshopMap))
                        {
                            gameMode = new Mode(_mode.Name, _mode.Config, workshopMap, mapGroups);
                        }
                        else if (_pluginState.Game.Maps.TryGetValue(_mode.DefaultMap, out IMap? defaultMap))
                        {
                            gameMode = new Mode(_mode.Name, _mode.Config, defaultMap, mapGroups);
                        }
                        else
                        {
                            _logger.LogWarning($"Cannot find default map {_mode.DefaultMap} in maps list for mode {_mode.Name}.");
                            gameMode = new Mode(_mode.Name, _mode.Config, mapGroups);
                        }
                    }
                    else
                    {
                        gameMode = new Mode(_mode.Name, _mode.Config, mapGroups);
                    }

                    _pluginState.Game.Modes.Add(_mode.Name, gameMode);
                }
                else
                {
                    _logger.LogWarning($"No mapgroups found for mode {_mode.Name}. No map list created.");
                }
            };

            if (_pluginState.Game.Modes.TryGetValue(_config.GameModes.Default.Name, out IMode? currentMode))
                _pluginState.Game.CurrentMode = currentMode;
            else
                _logger.LogWarning($"Cannot find mode {_config.GameModes.Default.Name} in mode list.");

            // The game only says "couldn't exec" in the console, and players would vote for a mode that changes nothing
            if (WarmupSnapshot.MissingConfigs(_pluginState.Game.Modes.Values, WarmupSnapshot.ReadCfg) is { Count: > 0 } missing)
                _logger.LogWarning("The cfg of these modes isn't in csgo/cfg, so choosing them only changes the map: {Modes}", string.Join(", ", missing));
        }
    }
}