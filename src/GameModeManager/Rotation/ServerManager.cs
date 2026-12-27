// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Commands;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;
using TimerFlags = CounterStrikeSharp.API.Modules.Timers.TimerFlags;
using CountdownTimer = GameModeManager.Common.CountdownTimer;

// Declare namespace
namespace GameModeManager.Rotation
{
    // Define class
    public class ServerManager : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private PluginState _pluginState;
        private StringLocalizer _localizer;
        private Config _config = new Config();
        private ILogger<ServerManager> _logger;
        private MapChooserBridge _mapChooser;
        private WarmupManager _warmupManager;
        private GameModeEvents _events;

        // Define class constructor
        public ServerManager(PluginState pluginState, ILogger<ServerManager> logger, StringLocalizer localizer, MapChooserBridge mapChooser, WarmupManager warmupManager, GameModeEvents events)
        {
            _logger = logger;
            _mapChooser = mapChooser;
            _warmupManager = warmupManager;
            _events = events;
            _localizer = localizer;
            _pluginState = pluginState;
        }

        // Define class properties
        private Timer? _holdTimer;
        private float _holdStarted;
        private float _holdLimit;
        private bool _holdTimedOut;
        private string? _askedMap; // The map GG1MapChooser was asked for (ChangeMapInPool), null for its own next map
        private const float HoldLimit = 180f; // Longest a map change holds players: host_workshop_map keeps the old map running while it downloads
        private const float ShortHoldLimit = 15f; // A map or changelevel to a map on disk changes within seconds: longer, and it failed

        // A change under way: GameModeManager's countdown or hold, or GG1MapChooser's countdown (from its decision, before the
        // hold sees it). Another change, or a vote, is refused then: it would be announced and lost, or race the first. GG1's
        // flag is taken back when the hold times out, and stops counting if it can't be, so a change it never made can't refuse
        // every other one.
        public bool MapChanging => _holdTimer != null || _pluginState.Game.CountdownRunning || (!_holdTimedOut && _mapChooser.MapChanging() == true);

        // GG1MapChooser is there, and not stuck on a change that failed
        private bool MapChooserWorks => _mapChooser.Available && !_holdTimedOut;

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        // Every map change ends in one of these commands, whoever started it, so they start the hold too
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;
            foreach (string command in new[] { "map", "changelevel", "host_workshop_map", "ds_workshop_changelevel" })
                plugin.Listen(command, OnMapChangeCommand);
        }

        // Define on map start behavior
        public void OnMapStart(string map)
        {
            _holdTimer = null;
            _pluginState.Game.MapHeld = false;
            _holdTimedOut = false;
            _askedMap = null; // That change is over. Kept, a vote's winner that fails on this map would be taken for it (GiveUpMapChange)
            _pluginState.Game.CountdownRunning = false;
            _countdownShown = false;

            // GG1MapChooser counts down 5 seconds before its command: hold players from when it decides, and show the countdown.
            // A mode entry's win ends in a mode change, so the warmup leaves the mode's cfg to the new mode.
            _plugin?.AddTimer(0.5f, () =>
            {
                if (!_holdTimedOut && _mapChooser.MapChanging() == true)
                {
                    HoldPlayers(modeChange: _mapChooser.NextIsMode());
                    ShowCountdown();
                }
            }, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
        }

        // Called from Plugin.Unload: the hold's and countdown's timers stop with the plugin, so players held for a change that
        // now won't come are let go
        public void Unload()
        {
            if (_holdTimer == null)
                return;
            _holdTimer = null;
            _pluginState.Game.MapHeld = false;
            PlayerExtensions.UnfreezePlayers();
        }

        // Define command handlers
        // From the server: the console, a cfg or another plugin. map and changelevel only change to a map on disk, so anything
        // else (a typo) is refused by the game and holds nobody, and the change takes seconds, so the hold is short. The
        // workshop commands download first.
        private HookResult OnMapChangeCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (player != null)
                return HookResult.Continue;

            // The server's first map command comes before the game is ready, with nobody to hold
            try
            {
                string name = command.ArgByIndex(0);
                bool workshop = name.Equals("host_workshop_map", StringComparison.OrdinalIgnoreCase) || name.Equals("ds_workshop_changelevel", StringComparison.OrdinalIgnoreCase);
                string map = command.ArgCount > 1 ? command.ArgByIndex(1) : "";
                if (workshop || (map.Length > 0 && Server.IsMapValid(map)))
                    HoldPlayers(limit: workshop ? HoldLimit : ShortHoldLimit);
            }
            catch (NativeException)
            {
            }

            return HookResult.Continue;
        }

        // Define class methods
        // The one place players get frozen for a map change. They stay frozen until the map ends: a new round, a respawn
        // or a closing menu would otherwise free them while a workshop map downloads.
        public void HoldPlayers(bool modeChange = false, float limit = HoldLimit)
        {
            if (_holdTimer != null)
                return;

            // Warmup ends with the map. A map change puts the mode back for the next map (its cfg brings back the plugins the
            // warmup's cfg unloaded); a mode change leaves that to the new mode's cfg.
            _warmupManager.EndWarmup(modeChange ? WarmupEnd.ModeChange : WarmupEnd.MapChange);
            // From here to the next map no other starts: the new mode's css_gamemode would be ignored for it (WarmupManager)
            _pluginState.Game.MapHeld = true;

            if (_config.Warmup.PerMap)
            {
                _pluginState.Game.WarmupScheduled = false;
                ResetWarmupOptions(); // The next map's cfg sets its own
            }

            Server.ExecuteCommand("bot_kick");
            PlayerExtensions.FreezePlayers();

            _holdStarted = Server.CurrentTime;
            _holdLimit = limit;
            _holdTimer = _plugin?.AddTimer(0.5f, () =>
            {
                if (Server.CurrentTime - _holdStarted < _holdLimit)
                {
                    PlayerExtensions.FreezePlayers();
                    return;
                }

                _logger.LogError("The map did not change within {Limit} seconds: unfreezing players.", _holdLimit);
                _holdTimer?.Kill();
                _holdTimer = null;
                _pluginState.Game.MapHeld = false;
                _mapChooser.GiveUpMapChange(_askedMap);
                _holdTimedOut = _mapChooser.MapChanging() == true;
                _askedMap = null;
                _countdownShown = false; // The next change shows its own
                PlayerExtensions.UnfreezePlayers();
            }, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
        }

        // False when a change is already under way: this one is refused (MapChanging)
        public bool ChangeMap(IMap nextMap, int delay)
        {
            return ChangeMap(delay, () => RunMapCommand(nextMap));
        }

        private void RunMapCommand(IMap nextMap)
        {
            _events.RaiseMapChanging(nextMap.Name);
            if (Server.IsMapValid(nextMap.Name))
                Server.ExecuteCommand($"changelevel \"{nextMap.Name}\"");
            else if (nextMap.WorkshopId != -1)
                Server.ExecuteCommand($"host_workshop_map \"{nextMap.WorkshopId}\"");
            else
                Server.ExecuteCommand($"ds_workshop_changelevel \"{nextMap.Name}\"");
        }

        // A map of the current mode, changed by GG1MapChooser so its recently played list knows about it. Directly when GG1 is
        // stuck on a change that failed.
        public bool ChangeMapInPool(IMap map)
        {
            if (MapChooserWorks)
                return ChangeMap(_config.Maps.Delay, () =>
                {
                    _askedMap = map.Name;
                    _mapChooser.ChangeToMap(map);

                    // GG1 does nothing if the name doesn't match one map in its list, which would leave players frozen
                    UnlessMapChanges(() =>
                    {
                        _logger.LogWarning("GG1MapChooser didn't change to {Map}: changing to it directly.", map.Name);
                        RunMapCommand(map);
                    });
                }, wait: MapChooserDelay);
            else
                return ChangeMap(map, _config.Maps.Delay);
        }

        // False, and nothing happens, when a change is already under way. continuing: this is the change under way, such as the
        // mode GG1 counted down to. wait: how long the change takes by itself once asked for, the last part of the countdown.
        private bool ChangeMap(int delay, Action change, bool modeChange = false, bool continuing = false, int wait = 0)
        {
            if (!continuing && MapChanging)
            {
                _logger.LogInformation("A map change is already under way: this request is ignored.");
                return false;
            }

            _askedMap = null;
            HoldPlayers(modeChange);

            // No delay: GG1MapChooser has already counted down its own 5 seconds (ShowCountdown), so change now
            if ((delay <= 0 && wait <= 0) || _plugin == null)
            {
                change();
                return true;
            }

            // Display Countdown
            // SharpTimer's HUD would sit under the countdown
            SharpTimerPlugin.HideHud();

            _pluginState.Game.CountdownRunning = true;
            _countdownShown = true; // GG1's wait is part of this one: not a second countdown for it (OnMapStart)
            new CountdownTimer(_plugin, delay, () =>
            {
                // Cleared even if the change fails: left set, it would refuse every change and rotation after it
                try
                {
                    change();
                }
                finally
                {
                    _pluginState.Game.CountdownRunning = false;
                }
            }, CountdownText, wait);
            return true;
        }

        private string CountdownText(CCSPlayerController player, int seconds)
        {
            using (MenuLanguages.For(player))
                return _localizer.Localize("map.changing-in", seconds);
        }

        // The countdown on screen for a map change GG1MapChooser decides (its vote): it waits 5 seconds (its ChangeMapInFive)
        // before its command, and shows nothing itself. Only the text: the change is GG1's, so nothing runs at the end.
        // One GameModeManager asks it for has its countdown already (ChangeMap).
        private const int MapChooserDelay = 5;
        private void ShowCountdown()
        {
            if (_countdownShown || _plugin == null)
                return;
            _countdownShown = true;
            SharpTimerPlugin.HideHud();
            new CountdownTimer(_plugin, MapChooserDelay, () => { }, CountdownText);
        }
        private bool _countdownShown;

        public bool ChangeMode(IMode mode)
        {
            return ChangeMode(mode, _config.Maps.Delay);
        }

        // A map from the mode's own list, picked by !mode <mode> <map>
        public bool ChangeMode(IMode mode, IMap map)
        {
            return ChangeMode(mode, _config.Maps.Delay, map);
        }

        // No delay is the change GG1MapChooser counted down to (its vote's winner was a mode), or one this class already holds
        // players for (ChangeToNextMap), so it isn't refused as a second change
        public bool ChangeMode(IMode mode, int delay, IMap? map = null)
        {
            bool accepted = ChangeMap(delay, () =>
            {
                // The new mode's cfg sets its own warmup waiting and ready-up, else the config's apply
                ResetWarmupOptions();

                // Execute mode config. Not before the countdown: its settings and restarts would hit the map being left.
                Server.ExecuteCommand($"exec {mode.Config}");

                // The map asked for, else the default map, else a random map
                IMap nextMap;
                if (map != null)
                    nextMap = map;
                else if (mode.DefaultMap == null)
                    nextMap = GetRandomMap(mode);
                else
                    nextMap = mode.DefaultMap;

                // The cfg runs first: its game_type and game_mode apply when the next map loads
                _plugin?.AddTimer(0.25f, () => RunMapCommand(nextMap), TimerFlags.STOP_ON_MAPCHANGE);
            }, modeChange: true, continuing: delay <= 0);

            if (accepted)
                _logger.LogInformation("Changing the mode from {Current} to {Mode}", _pluginState.Game.CurrentMode.Name, mode.Name);
            return accepted;
        }

        // GG1MapChooser picks the next map (its vote, else random from the mode's pool); GameModeManager only
        // decides when, and rotates the mode when it's due
        public void TriggerRotation()
        {
            // Rotation off: GameModeManager leaves the map alone (GG1's own WinDrawSettings can change it instead)
            if (!_pluginState.Game.RotationsEnabled)
                return;

            // MatchZy changes the maps of a loaded series itself
            if (MatchZyMatch.Series)
            {
                _logger.LogInformation("No rotation: a MatchZy series is on.");
                return;
            }

            // The win panel, the time limit and the empty server timer can all ask for the same change
            if (MapChanging)
                return;

            // A next map or mode that was picked goes first. Picked over the mode change that's due, a map leaves it due: it
            // comes at the end of that one, not a whole Rotation.ModeInterval later.
            bool modeDue = _mapChooser.ModeChangeDue();
            bool picked = _mapChooser.NextMapChosen();
            if (!modeDue || !picked || _mapChooser.NextIsMode())
                _pluginState.Game.MapRotations++;
            _pluginState.Game.RotationStarted = true;

            // A rotation has to end up somewhere else: not the current mode, and not a mode with no maps.
            // ModeVote "vote": GG1's pool is only modes on this map, so its winner (or random pick) is the new mode.
            List<IMode> modes = _mapChooser.RotationModes();
            if (!modeDue || picked || modes.Count == 0 || _mapChooser.ModesOnly)
            {
                ChangeToNextMap();
                return;
            }

            IMode nextMode = _mapChooser.PickRandom(modes)!; // For this many players, and not played recently, when it can
            PlayerFeedback.ChatAll(_localizer, "rotation.change-mode", nextMode.Name);
            ChangeMode(nextMode);
        }

        private void ChangeToNextMap()
        {
            HoldPlayers();

            // GG1 skips the change while its vote runs, which would leave the server sitting on the win panel. The countdown
            // starts after the vote too: before it, players would see it run out and start again.
            if (_mapChooser.VoteInProgress())
            {
                _plugin?.AddTimer(1.0f, ChangeToNextMap, TimerFlags.STOP_ON_MAPCHANGE);
                return;
            }

            // The vote made the change itself: it's on its way, with its countdown (OnMapStart)
            if (!_holdTimedOut && _mapChooser.MapChanging() == true)
                return;

            ChangeMap(_config.Maps.Delay, AskForNextMap, continuing: true, wait: MapChooserWorks ? MapChooserDelay : 0);
        }

        private void AskForNextMap()
        {
            // A vote that started during the countdown (a longer Maps.Delay): its end shows a countdown of its own
            if (_mapChooser.VoteInProgress())
            {
                _countdownShown = false;
                _plugin?.AddTimer(1.0f, AskForNextMap, TimerFlags.STOP_ON_MAPCHANGE);
                return;
            }

            _mapChooser.ChangeToNextMap();

            // GG1 does nothing when it has no map to give (all played recently, invalid mapcycle), or isn't installed, which
            // would leave the server sitting on the win panel
            UnlessMapChanges(() =>
            {
                // A modes-only pool means the mode is changing: a random one of the rotation's modes
                List<IMode> modes = _mapChooser.RotationModes();
                if (_mapChooser.ModesOnly && modes.Count > 0)
                {
                    IMode nextMode = _mapChooser.PickRandom(modes)!;
                    _logger.LogWarning("GG1MapChooser has no next mode: changing to {Mode}.", nextMode.Name);
                    ChangeMode(nextMode, 0);
                    return;
                }

                IMap nextMap = GetRandomMap(_pluginState.Game.CurrentMode);
                _logger.LogWarning("GG1MapChooser has no next map: changing to {Map}.", nextMap.Name);
                RunMapCommand(nextMap);
            });
        }

        // Runs fallback when GG1 was asked to change the map and didn't start: at the end of the countdown on screen, or now
        // when GG1 isn't there or is stuck on a change that failed. When its flag can't be read (an update changed it), waits out its five seconds instead of
        // guessing: still on this map by then, it didn't change. The timers stop at a map change, so a change GG1 did make is
        // never overridden.
        private void UnlessMapChanges(Action fallback)
        {
            if (!MapChooserWorks)
            {
                fallback();
                return;
            }

            _plugin?.AddTimer(2.0f, () =>
            {
                bool? changing = _mapChooser.MapChanging();
                if (changing == false)
                    _plugin?.AddTimer(MapChooserDelay - 2.0f, fallback, TimerFlags.STOP_ON_MAPCHANGE);
                else if (changing == null)
                    _plugin?.AddTimer(8.0f, fallback, TimerFlags.STOP_ON_MAPCHANGE);
            }, TimerFlags.STOP_ON_MAPCHANGE);
        }

        public void TriggerScheduleChange(ScheduleEntry state)
        {
            if (_pluginState.Game.Modes.TryGetValue(state.Mode, out IMode? _mode) && !_pluginState.Game.CurrentMode.Equals(_mode))
                ChangeMode(_mode);
        }

        // Warmup.MinPlayers, Ready and ReadyPercent from the config, before a mode or map cfg sets its own
        public void ResetWarmupOptions()
        {
            _pluginState.Game.WarmupMinPlayers = _config.Warmup.MinPlayers;
            _pluginState.Game.WarmupReady = _config.Warmup.Ready;
            _pluginState.Game.WarmupReadyPercent = _config.Warmup.ReadyPercent;
        }

        public IMap GetRandomMap(IMode mode)
        {
            if (mode.MapSet.Count == 0)
            {
                _logger.LogError($"Mode '{mode.Name}' has no maps; staying on the current map.");
                return _pluginState.Game.CurrentMap;
            }
            return mode.MapSet.ElementAt(new Random().Next(0, mode.MapSet.Count));
        }
    }
}
