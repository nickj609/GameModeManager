// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Commands;

// Declare namespace
namespace GameModeManager.Warmup
{
    // Define enum
    // How GameModeManager's warmup ended: each way runs the same teardown (EndWarmup), which does only what's left to do
    public enum WarmupEnd
    {
        Finished,   // Its time ran out, an admin or the API ended it, everyone was ready, or the server emptied: the match starts
        MapChange,  // The map is changing: the mode's cfg runs again for the next map, bringing back the plugins the warmup unloaded
        ModeChange, // The mode is changing: the new mode's cfg runs next, so the old one's doesn't
        Unload,     // GameModeManager unloads or reloads: the mode comes back and the game's warmup ends, without a match restart
    }

    // Define class
    public class WarmupManager : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private PluginState _pluginState;
        private StringLocalizer _localizer;
        private GameModeEvents _events;
        private Config _config = new Config();
        private ILogger<WarmupManager> _logger;

        // Define class constructor
        public WarmupManager(PluginState pluginState, ILogger<WarmupManager> logger, StringLocalizer localizer, GameModeEvents events)
        {
            _logger = logger;
            _localizer = localizer;
            _events = events;
            _pluginState = pluginState;
        }

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
            _pluginState.Game.PerMapWarmup = _config.Warmup.PerMap;
            _pluginState.Game.WarmupMinPlayers = _config.Warmup.MinPlayers;
            _pluginState.Game.WarmupReady = _config.Warmup.Ready;
            _pluginState.Game.WarmupReadyPercent = _config.Warmup.ReadyPercent;
        }

        // Define class properties
        private bool _firstPlayerJoined = false;
        private float _warmupStarted;
        private const float StartSettleTime = 1.0f; // Seconds for the warmup's restart to finish before its cfg runs
        private const string RandomMode = "Random";
        private bool _random;
        private int _run; // Each warmup's number: a cfg still waiting for a warmup that has ended, or been started over, doesn't run
        private readonly WarmupSnapshot _snapshot = new();
        public bool RandomWarmup => _random;

        // WarmupGate's: a warmup started (the game's warmup timer runs from the start) or ended (the gate lets go of the timer)
        public event Action? Started;
        public event Action? Ended;

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        { 
            _plugin = plugin;
            if (_config.Warmup.Enabled)
            {
                plugin.RegisterEventHandler<EventWarmupEnd>(EventWarmupEndHandler, HookMode.Pre);
                plugin.RegisterEventHandler<EventPlayerDisconnect>(EventPlayerDisconnectHandler, HookMode.Post);
                plugin.RegisterEventHandler<EventPlayerConnectFull>(EventPlayerConnectFullHandler, HookMode.Post);
                plugin.Listen("mp_warmup_end", OnWarmupEndCommand);
                plugin.Listen("css_gamemode", OnGameModeCommand);

                foreach(WarmupModeEntry _mode in _config.Warmup.List)
                {
                    IMode _warmupMode = new Mode(_mode.Name, _mode.Config, new HashSet<IMapGroup>());
                    _pluginState.Game.WarmupModes.TryAdd(_warmupMode.Name, _warmupMode);
                }

                // Every other cfg in the warmup folder is a warmup mode too, named by its "// name: ..." header
                AddFromFolder();

                // Set default warmup mode. "Random" picks one of them each time a warmup starts.
                _random = _config.Warmup.Default.Name.Equals(RandomMode, StringComparison.OrdinalIgnoreCase);
                if (_random && _pluginState.Game.WarmupModes.Count > 0)
                    _pluginState.Game.WarmupMode = _pluginState.Game.WarmupModes.Values.First();
                else if(_pluginState.Game.WarmupModes.TryGetValue(_config.Warmup.Default.Name, out IMode? warmupMode))
                    _pluginState.Game.WarmupMode = warmupMode;
                else
                    _logger.LogError($"Unable to find warmup mode {_config.Warmup.Default.Name} in warmup mode list.");

                if (WarmupSnapshot.MissingConfigs(_pluginState.Game.WarmupModes.Values, WarmupSnapshot.ReadCfg) is { Count: > 0 } missing)
                    _logger.LogWarning("The cfg of these warmup modes isn't in csgo/cfg, so they do nothing: {Modes}", string.Join(", ", missing));
            }
        }

        // Define on map start behavior
        // A map change by another plugin (GG1MapChooser, CS2-SimpleAdmin) skips ServerManager.ChangeMap, and the game's own at a
        // match's end skips the hold too, so the new map must not inherit a running warmup or its settings. WarmupScheduled
        // stays: a mode cfg may have scheduled it for this map. Loaded mid-map, the map's first player may be here already.
        public void OnMapStart(string map)
        {
            EndWarmup(WarmupEnd.MapChange);
            _firstPlayerJoined = _pluginState.ResumingMap && PlayerExtensions.ValidPlayerCount(false) > 0;
        }
        
        // Define class methods
        // The cfgs in cfg/warmup that Warmup.List doesn't name, each a warmup mode: its "// name: ..." header, else its file name
        private void AddFromFolder()
        {
            string folder = Path.Combine(PluginState.GameController.ConfigDirectory, "warmup");
            if (!Directory.Exists(folder))
                return;

            HashSet<string> listed = _config.Warmup.List.Select(entry => entry.Config.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(folder, "*.cfg").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string config = $"warmup/{Path.GetFileName(file)}";
                if (listed.Contains(config))
                    continue;

                string name = ConfigMetadata.Read(file).Name ?? System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(Path.GetFileNameWithoutExtension(file).Replace("_", " "));
                if (_pluginState.Game.WarmupModes.TryAdd(name, new Mode(name, config, new HashSet<IMapGroup>())))
                    _logger.LogInformation("Warmup mode {Name} from {Config}", name, config);
            }
        }

        public bool ScheduleWarmup(string modeName)
        {
            // "none": no warmup on this map or mode. "random": a different warmup mode each time.
            if (modeName.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                _pluginState.Game.WarmupScheduled = false;
                return true;
            }
            _random = modeName.Equals(RandomMode, StringComparison.OrdinalIgnoreCase) && _pluginState.Game.WarmupModes.Count > 0;
            if (_random)
            {
                _pluginState.Game.WarmupScheduled = true;
                return true;
            }

            if(_pluginState.Game.WarmupModes.TryGetValue(modeName, out IMode? warmupMode) || _pluginState.Game.Modes.TryGetValue(modeName, out warmupMode))
            {   
                _pluginState.Game.WarmupMode = warmupMode;
                _pluginState.Game.WarmupScheduled = true;
                return true;
            } 
            else
            {
                _logger.LogError($"Warmup mode {modeName} not found.");
                return false;  
            } 
        }
        
        // The scheduled warmup, when the map's first player joins. Not while MatchZy is loaded: its matches have their own warmup
        // and ready-up (an admin can still start one). "Random" picks a different warmup mode here, each time one starts on its
        // own; an admin's pick (RunWarmup) is the warmup they get. Arms Race has none, also when the mode before it scheduled one.
        public void StartWarmup(IMode warmupMode)
        {
            if (!_pluginState.Game.WarmupScheduled || _pluginState.Game.WarmupRunning || LoadedPlugins.IsLoaded(LoadedPlugins.MatchZy) || GameRules.ArmsRace)
                return;

            if (_random && _pluginState.Game.WarmupModes.Count > 0)
                _pluginState.Game.WarmupMode = warmupMode = _pluginState.Game.WarmupModes.Values.ElementAt(Random.Shared.Next(_pluginState.Game.WarmupModes.Count));

            RunWarmup(warmupMode);
        }

        // GameModeManager owns the warmup's length and start, so the cfg only says what the warmup plays like and it works
        // whether the game's own warmup is running or a mode's cfg has already ended it. The cfg runs after the warmup has
        // started, so a restart can't undo it, then players respawn because weapons and spawns only apply on a new spawn.
        // False, and nothing happens, while the map or mode changes: the warmup would end with the map, and a new mode's
        // css_gamemode would be ignored for it (OnGameModeCommand), so the new map would run with the old mode.
        public bool RunWarmup(IMode warmupMode)
        {
            if (_pluginState.Game.MapHeld)
                return false;

            // Started over another: the first one's settings go back before this one's are saved
            if (_pluginState.Game.WarmupRunning)
                _snapshot.Restore();

            int run = ++_run;
            _pluginState.Game.WarmupRunning = true;
            _events.RaiseWarmupStarted(warmupMode);
            _warmupStarted = Server.CurrentTime;
            Started?.Invoke();

            // A timer left paused (a ready-up a map change cut short, a MatchZy warmup before its mode was left) would freeze
            // this warmup's countdown. MatchZy's own warmup keeps its pause.
            if (!LoadedPlugins.IsLoaded(LoadedPlugins.MatchZy))
                Server.ExecuteCommand("mp_warmup_pausetimer 0");

            if (_config.Warmup.Time > 0)
                Server.ExecuteCommand($"mp_warmuptime {_config.Warmup.Time:0}; mp_warmuptime_all_players_connected {_config.Warmup.Time:0}");

            Server.ExecuteCommand("mp_do_warmup_period 1; mp_warmup_online_enabled 1; mp_warmup_start");
            PlayerFeedback.ChatAll(_localizer, "warmup.start.message",  warmupMode.Name);

            _plugin?.AddTimer(StartSettleTime, () =>
            {
                if (run != _run || !_pluginState.Game.WarmupRunning)
                    return;

                // What the cfg is about to change, for its end
                _snapshot.Take(warmupMode.Config);
                RoundStartHook.Ran(warmupMode.Config);
                Server.ExecuteCommand($"exec {warmupMode.Config}");
                _plugin?.AddTimer(0.25f, RespawnPlayers, TimerFlags.STOP_ON_MAPCHANGE); // The cfg runs from the command queue first
            }, TimerFlags.STOP_ON_MAPCHANGE);
            return true;
        }

        private static void RespawnPlayers()
        {
            foreach (var player in PlayerExtensions.ValidPlayers(true).Where(p => p.Team is CsTeam.Terrorist or CsTeam.CounterTerrorist))
            {
                player.RemoveWeapons();
                player.Respawn();
            }
        }

        public void EndWarmup()
        {
           if (_pluginState.Game.WarmupRunning)
            {
                TearDown(WarmupEnd.Finished);
                PlayerFeedback.ChatAll(_localizer, "warmup.end.message",  _pluginState.Game.CurrentMode.Name);
            }
        }

        // A warmup cut short by a map change, a mode change or an unload: the same teardown, without restarting the match
        public void EndWarmup(WarmupEnd how)
        {
            if (how == WarmupEnd.Finished)
                EndWarmup();
            else if (_pluginState.Game.WarmupRunning)
                TearDown(how);
        }

        // The one way a warmup ends. Its cfg's settings go back to what they were (WarmupSnapshot), then the mode's cfg runs on
        // top: a warmup cfg unloads the mode's plugins (unload_plugins.cfg) and that brings them back. Not on a mode change,
        // where the new mode's cfg runs next and the old one's would load the old mode's plugins.
        private void TearDown(WarmupEnd how)
        {
            // First: a mode cfg's mp_warmup_end is let through from here (OnWarmupEndCommand), and a cfg still waiting doesn't run
            _pluginState.Game.WarmupRunning = false;
            _run++;

            _snapshot.Restore();
            if (how != WarmupEnd.ModeChange)
            {
                Server.ExecuteCommand($"exec {_pluginState.Game.CurrentMode.Config}");
                RoundStartHook.Reset(_pluginState.Game.CurrentMode);
            }

            Ended?.Invoke();
            _events.RaiseWarmupEnded();

            // The game's own warmup, which GameModeManager started (mp_warmup_start), ends too; a warmup per map is then over
            if (GameWarmupEnd(how) is string end)
            {
                Server.ExecuteCommand(end);
                if (_pluginState.Game.PerMapWarmup)
                    _pluginState.Game.WarmupScheduled = false;
            }
        }

        // What ends the game's warmup when GameModeManager's ends. Finished: the match starts over, so the warmup's kills and
        // money don't count. Unload: the game's warmup ends as it is, without a restart, as nothing would end it after (its
        // timer held by a ready-up, or a warmup time longer than the map). A map or mode change ends it with the map.
        internal static string? GameWarmupEnd(WarmupEnd how) => how switch
        {
            WarmupEnd.Finished => "mp_restartgame 1; mp_warmup_end",
            WarmupEnd.Unload => "mp_warmup_end",
            _ => null
        };

        // Define event handlers
        // The first player of the map starts it, even when several finish loading together, or the first after the server was empty
        public HookResult EventPlayerConnectFullHandler(EventPlayerConnectFull @event, GameEventInfo info)
        {
            if (@event.Userid is not { IsBot: false, IsHLTV: false })
                return HookResult.Continue;

            if (!_firstPlayerJoined || PlayerExtensions.ValidPlayerCount(false) <= 1)
            {
                _firstPlayerJoined = true;
                StartWarmup(_pluginState.Game.WarmupMode);
            }

            return HookResult.Continue;
        }

        // Mode cfgs end the game's warmup with mp_warmup_end, some of them several seconds after the map starts. That must not
        // end this one: EndWarmup clears WarmupRunning before its own mp_warmup_end runs.
        // MatchZy ends its warmup the same way when everyone is ready, so with MatchZy loaded nothing is held back.
        private HookResult OnWarmupEndCommand(CCSPlayerController? player, CommandInfo command)
        {
            return _pluginState.Game.WarmupRunning && !LoadedPlugins.IsLoaded(LoadedPlugins.MatchZy) ? HookResult.Handled : HookResult.Continue;
        }

        // A game mode can be the warmup (css_warmupmode, the API), and its cfg runs css_gamemode, which would make the warmup the
        // current mode. The warmup cfgs never do, and the teardown clears WarmupRunning before the mode's cfg runs, so only a
        // mode's cfg run during the warmup is held back.
        private HookResult OnGameModeCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (player != null || !_pluginState.Game.WarmupRunning)
                return HookResult.Continue;

            _logger.LogInformation("css_gamemode {Mode} ignored: the warmup is running, and the mode stays {Current}.", command.ArgByIndex(1), _pluginState.Game.CurrentMode.Name);
            return HookResult.Handled;
        }

        public HookResult EventWarmupEndHandler(EventWarmupEnd @event, GameEventInfo info)
        {
            // Starting warmup can end the game's own warmup first: that isn't this warmup ending
            if (Server.CurrentTime - _warmupStarted > StartSettleTime + 1.0f)
                EndWarmup();

            return HookResult.Continue;
        }

        // The last player left: the warmup ends now, not when the server wakes from hibernation for the next one. The player
        // leaving can still count as connected in this event, so they're left out.
        public HookResult EventPlayerDisconnectHandler(EventPlayerDisconnect @event, GameEventInfo info)
        {
            if (ServerExtensions.IsServerEmpty(@event.Userid))
            {
                EndWarmup();
            }
            return HookResult.Continue;
        }
    }
}