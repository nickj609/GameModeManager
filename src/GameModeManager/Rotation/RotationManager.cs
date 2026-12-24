// Included libraries
using CounterStrikeSharp.API;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;
using TimerFlags = CounterStrikeSharp.API.Modules.Timers.TimerFlags;
 
// Declare namespace
namespace GameModeManager.Rotation
{
    // Define class
    public class RotationManager : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private Timer? _rotationTimer;
        private PluginState _pluginState;
        private ServerManager _serverManager;
        private MapChooserBridge _mapChooser;
        private GameRules _gameRules;
        private StringLocalizer _localizer;
        private ILogger<RotationManager> _logger;
        private Config _config = new Config();

        // Define class constructor
        public RotationManager(ServerManager serverManager, PluginState pluginState, MapChooserBridge mapChooser, GameRules gameRules, StringLocalizer localizer, ILogger<RotationManager> logger)
        {
            _logger = logger;
            _localizer = localizer;
            _gameRules = gameRules;
            _mapChooser = mapChooser;
            _pluginState = pluginState;
            _serverManager = serverManager;
        }

        // Define class properties
        private bool _mapStarted;
        private bool _modeDueLastMap;
        private IMode? _lastMode;
        private bool _hibernationOff; // This plugin turned sv_hibernate_when_empty off to rotate the empty server, so it turns it back on
        private DateTime _scheduleHandled;   // The latest schedule time already acted on
        private ScheduleEntry? _scheduleDue; // A schedule entry that came due with people playing, waiting to be handed on
        private const float ScheduleCheck = 30f; // Seconds between looks at the clock

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
            _pluginState.Game.RotationsEnabled = _config.Rotation.Enabled;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        { 
            _plugin = plugin;

            // Register event handlers
            plugin.RegisterEventHandler<EventCsWinPanelMatch>(EventCsWinPanelMatchHandler);
            plugin.RegisterEventHandler<EventPlayerDisconnect>(EventPlayerDisconnectHandler);
            plugin.RegisterEventHandler<EventPlayerConnectFull>(EventPlayerConnectFullHandler);

            // Mode schedules go by the wall clock, looked at every 30 seconds and when the first player joins. One long timer per
            // entry fired late: timers don't run while an empty server hibernates, so a 17:00 change after an empty afternoon
            // came hours later, mid-game. Only times from now on count, as before: a restart doesn't change the mode.
            if (_config.Rotation.ModeSchedules)
            {
                _scheduleHandled = LatestDue(_config.Rotation.Schedule, DateTime.Now)?.At ?? DateTime.MinValue;
                plugin.AddTimer(ScheduleCheck, () => CheckSchedule(firstJoin: false), TimerFlags.REPEAT);
            }
        }

        // Define on map start behavior
        // A map left early (RTV, an admin's map change) isn't a rotation, so TriggerRotation didn't count it. It counts when
        // CountSkippedMaps is on, and always when it changed the mode on the map that was due to: that change was the rotation.
        public void OnMapStart(string map)
        {
            if (_mapStarted && !_pluginState.Game.RotationStarted)
            {
                bool modeChanged = _lastMode != null && !_pluginState.Game.CurrentMode.Equals(_lastMode);
                if (_config.Rotation.CountSkippedMaps || (_modeDueLastMap && modeChanged))
                    _pluginState.Game.MapRotations++;
            }

            _mapStarted = true;
            _pluginState.Game.RotationStarted = false;
            _lastMode = _pluginState.Game.CurrentMode;
            _modeDueLastMap = _mapChooser.ModeChangeDue();
        }

        // Called from Plugin.Unload: nothing rotates the empty server after it, so hibernation goes back on
        public void Unload()
        {
            StopEmptyRotation();
        }

        // Define class methods
        // Rotating the empty server needs hibernation off: a hibernating server runs no timers
        private void StartEmptyRotation()
        {
            if (ServerExtensions.IsHibernationEnabled())
            {
                Server.ExecuteCommand("sv_hibernate_when_empty false");
                _hibernationOff = true;
            }
            _rotationTimer ??= _plugin?.AddTimer(_config.Rotation.CustomTimeLimit, OnEmptyRotationTimer, TimerFlags.REPEAT);
        }

        // When someone joins, it's turned off (admin menu, web panel) or the plugin unloads. Hibernation goes back on only if
        // this plugin turned it off: a server.cfg that keeps it off stays that way.
        private void StopEmptyRotation()
        {
            _rotationTimer?.Kill();
            _rotationTimer = null;
            if (_hibernationOff)
            {
                Server.ExecuteCommand("sv_hibernate_when_empty true");
                _hibernationOff = false;
            }
        }

        private void OnEmptyRotationTimer()
        {
            if (!_config.Rotation.WhenServerEmpty || !ServerExtensions.IsServerEmpty())
            {
                StopEmptyRotation();
                return;
            }
            _serverManager.TriggerRotation();
        }

        // The schedule entry whose time came last, at or before now (yesterday's last one before today's first), and when.
        // Null when no entry has a time.
        internal static (ScheduleEntry Entry, DateTime At)? LatestDue(IEnumerable<ScheduleEntry> schedule, DateTime now)
        {
            (ScheduleEntry Entry, DateTime At)? latest = null;
            foreach (ScheduleEntry entry in schedule)
            {
                if (!DateTime.TryParse(entry.Time, out DateTime time))
                    continue;

                DateTime at = now.Date + time.TimeOfDay;
                if (at > now)
                    at = at.AddDays(-1);
                if (latest == null || at > latest.Value.At)
                    latest = (entry, at);
            }
            return latest;
        }

        // A time that came since the last look: when several did (a hibernating server sees none), only the latest counts
        private void CheckSchedule(bool firstJoin)
        {
            if (LatestDue(_config.Rotation.Schedule, DateTime.Now) is { } due && due.At > _scheduleHandled)
            {
                _scheduleHandled = due.At;
                _scheduleDue = due.Entry;
                _logger.LogInformation("Schedule {Time}: {Mode} is due", due.Entry.Time, due.Entry.Mode);
            }
            if (_scheduleDue != null)
                ApplySchedule(firstJoin);
        }

        // An empty server, the first player to join and a warmup change now. With people mid-match it starts next map, through
        // GG1MapChooser's next map like an admin's Set next mode. A vote running or a next map already picked waits for the
        // next look; so does a map change under way.
        private void ApplySchedule(bool firstJoin)
        {
            ScheduleEntry entry = _scheduleDue!;
            if (!_pluginState.Game.Modes.TryGetValue(entry.Mode, out IMode? mode) || _pluginState.Game.CurrentMode.Equals(mode))
            {
                _scheduleDue = null; // Already on it, or not a mode (the config check warned)
                return;
            }
            if (_pluginState.Game.CountdownRunning || _mapChooser.MapChanging() == true)
                return;

            bool midMatch = !firstJoin && !ServerExtensions.IsServerEmpty() && !_gameRules.WarmupRunning && !_pluginState.Game.WarmupRunning;
            if (!midMatch)
            {
                ChangeToScheduled(entry, mode);
                return;
            }

            if (!_mapChooser.Available || _mapChooser.VoteInProgress() || _mapChooser.NextMapChosen() || !_mapChooser.SetNextMode(mode))
                return;
            _scheduleDue = null;
            _logger.LogInformation("Schedule {Time}: {Mode} starts next map", entry.Time, mode.Name);
            PlayerFeedback.ChatAll(_localizer, "schedule.next-map", mode.Name);
        }

        private void ChangeToScheduled(ScheduleEntry entry, IMode mode)
        {
            _scheduleDue = null;
            _logger.LogInformation("Schedule {Time}: changing to {Mode}", entry.Time, mode.Name);
            PlayerFeedback.ChatAll(_localizer, "schedule.change-now", mode.Name);
            _serverManager.TriggerScheduleChange(entry);
        }

        // Define event handlers
        // A scheduled mode still waiting at the end of the match (no GG1MapChooser, or a vote held it up) is the next map
        public HookResult EventCsWinPanelMatchHandler(EventCsWinPanelMatch @event, GameEventInfo info)
        {
            if (_scheduleDue != null && _pluginState.Game.RotationsEnabled && !_pluginState.Game.CountdownRunning && _mapChooser.MapChanging() != true
                && _pluginState.Game.Modes.TryGetValue(_scheduleDue.Mode, out IMode? mode) && !_pluginState.Game.CurrentMode.Equals(mode))
            {
                ChangeToScheduled(_scheduleDue, mode);
                return HookResult.Continue;
            }

            _serverManager.TriggerRotation();
            return HookResult.Continue;
        }

        public HookResult EventPlayerConnectFullHandler(EventPlayerConnectFull @event, GameEventInfo info)
        {
            int players = PlayerExtensions.ValidPlayerCount(false);
            if (players > 0)
                StopEmptyRotation();

            // The first player wakes a hibernating server: a time that came while it slept applies before a match starts
            if (_config.Rotation.ModeSchedules && players == 1 && @event.Userid is { IsValid: true, IsBot: false, IsHLTV: false })
                CheckSchedule(firstJoin: true);

            return HookResult.Continue;
        }

        public HookResult EventPlayerDisconnectHandler(EventPlayerDisconnect @event, GameEventInfo info)
        {
            if (_config.Rotation.WhenServerEmpty && ServerExtensions.IsServerEmpty())
                StartEmptyRotation();

            return HookResult.Continue;
        }
    }
}