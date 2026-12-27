// Included libraries
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Modes
{
    // Define class
    // What every mode's cfgs set and load (ModeCfg), for the web panel and !game. Read again at each map start, so an edited cfg
    // counts from the next map; a reload of GameModeManager has a map start of its own. It's a hundred files or so on a server with
    // Kus's modes, so off the game thread: until the first read is done, nothing is known.
    public class ModeCfgs : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private PluginState _pluginState;
        private ILogger<ModeCfgs> _logger;
        private volatile Dictionary<string, ModeCfg?> _cfgs = new(); // Replaced whole, never changed
        private bool _warned;

        // Define class constructor
        public ModeCfgs(PluginState pluginState, ILogger<ModeCfgs> logger)
        {
            _logger = logger;
            _pluginState = pluginState;
        }

        // Define on map start behavior
        public void OnMapStart(string mapName)
        {
            List<(string Name, string Config)> modes = _pluginState.Game.Modes.Values.Select(mode => (mode.Name, mode.Config)).ToList();
            _ = Task.Run(() => Read(modes, WarmupSnapshot.ReadCfg));
        }

        // Define class methods
        // Null until it's read, and for a mode whose cfg isn't there
        public ModeCfg? Of(string mode) => _cfgs.GetValueOrDefault(mode);

        internal void Read(List<(string Name, string Config)> modes, Func<string, string?> readFile)
        {
            try
            {
                // Each file once: most modes run the same ones
                var files = new Dictionary<string, string?>();
                string? ReadOnce(string cfg) => files.TryGetValue(cfg, out string? text) ? text : files[cfg] = readFile(cfg);
                _cfgs = modes.ToDictionary(mode => mode.Name, mode => ModeCfg.Read(mode.Config, ReadOnce));
            }
            catch (Exception error)
            {
                if (!_warned)
                    _logger.LogWarning(error, "Couldn't read what the modes' cfgs set, so the web panel shows no rules for them and !game no mode commands: {Error}", error.Message);
                _warned = true;
            }
        }
    }
}
