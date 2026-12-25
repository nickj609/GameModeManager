// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using CounterStrikeSharp.API.Modules.Cvars;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

// Declare namespace
namespace GameModeManager.Rotation
{
    // Define class
    public class TimeLimitManager : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Config _config = new();
        private readonly GameRules _gameRules;
        private ILogger<TimeLimitManager> _logger;
        private readonly PluginState _pluginState;
        private readonly ServerManager _serverManager;

        // Define class constructor
        public TimeLimitManager(GameRules gameRules, ServerManager serverManager, PluginState pluginState, ILogger<TimeLimitManager> logger)
        {
            _logger = logger;
            _gameRules = gameRules;
            _pluginState = pluginState;
            _serverManager = serverManager;
        }

        // Define class properties
        private Plugin? _plugin;
        private Timer? timer;
        private ConVar? timeLimit;
        private float? _savedTimeLimit;  // mp_timelimit before a custom limit changed it, put back when that limit ends
        private float _writtenTimeLimit; // What the custom limit wrote, so a value set since (a cfg, an admin) isn't undone
        private float _customOffset;     // Seconds of the match played when the custom limit started
        private decimal StandardTimeLimitValue => (decimal)(timeLimit?.GetPrimitiveValue<float>() ?? 0F) * 60M;
        private bool StandardUnlimitedTime => StandardTimeLimitValue <= 0;

        // Calculate time played
        private decimal timePlayed
        {
            get
            {
                if (_gameRules.WarmupRunning)
                    return 0;

                if (_pluginState.TimeLimit.CustomLimit && _pluginState.TimeLimit.CustomStartTime > 0)
                    return (decimal)(Server.CurrentTime - _pluginState.TimeLimit.CustomStartTime);
                else if (!_pluginState.TimeLimit.CustomLimit)
                    return (decimal)(Server.CurrentTime - _gameRules.GameStartTime);
                else
                    return 0;
            }
        }

        // Calculate time remaining
        private decimal timeRemaining
        {
            get
            {
                if (_pluginState.TimeLimit.CustomLimit)
                {
                    if (_pluginState.TimeLimit.CustomStartTime > 0 && _pluginState.TimeLimit.Duration > 0)
                    {
                        decimal elapsed = (decimal)(Server.CurrentTime - _pluginState.TimeLimit.CustomStartTime);
                        decimal totalDuration = (decimal)_pluginState.TimeLimit.Duration; 
                        decimal remaining = totalDuration - elapsed;
                        return remaining > 0 ? remaining : 0;
                    }
                    return 0;
                }
                else
                {
                    if (StandardUnlimitedTime)
                        return 0;

                    decimal standardTotal = StandardTimeLimitValue;
                    decimal standardPlayed = timePlayed;

                    if (standardPlayed >= standardTotal)
                        return 0;

                    return standardTotal - standardPlayed;
                }
            }
        }

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;

            if (_config.Commands.TimeLimit)
            {
                LoadCvar();
                plugin.RegisterEventHandler<EventGameEnd>(EventGameEndHandler);
                plugin.RegisterEventHandler<EventPlayerDisconnect>(EventPlayerDisconnectHandler);
                plugin.RegisterEventHandler<EventRoundAnnounceMatchStart>(EventRoundAnnounceMatchStartHandler);
            }
        }

        // Define on map start behavior
        public void OnMapStart(string map)
        {
            LoadCvar();

            // Also stops the last map's timer, which would rotate this map when it fires
            DisableTimeLimit();
        }

        // Define class methods
        public bool UnlimitedTime()
        {
            return StandardUnlimitedTime;
        }

        public decimal TimeRemaining()
        {
            timeLimit ??= ConVar.Find("mp_timelimit");
            return timeRemaining;
        }

        // Whether this map has a time limit at all: a custom one from !timelimit, or mp_timelimit
        public bool HasTimeLimit()
        {
            timeLimit ??= ConVar.Find("mp_timelimit");
            return _pluginState.TimeLimit.CustomLimit ? _pluginState.TimeLimit.Duration > 0 : !StandardUnlimitedTime;
        }

        private void LoadCvar()
        {
            timeLimit = ConVar.Find("mp_timelimit");
        }

        // restore false keeps mp_timelimit as the custom limit set it until the next map start: putting it back while the map
        // change counts down could end this match first
        public void DisableTimeLimit(bool restore = true)
        {
            if (timer != null)
            {
                timer.Kill();
                timer = null;
            }
            if (restore)
                RestoreTimeLimit();

            _pluginState.TimeLimit.CustomLimit = false;
            _pluginState.TimeLimit.Enabled = false;
            _pluginState.TimeLimit.Duration = 0f;
            _pluginState.TimeLimit.CustomStartTime = 0f;
            _logger.LogDebug("Time limit timer disabled and state reset.");
        }

        // GG1MapChooser's "extend map" vote raises mp_timelimit: keep playing until the new limit, then rotate
        private void OnTimeLimitReached()
        {
            if (_pluginState.TimeLimit.CustomLimit)
            {
                float extended = ExtendedDuration((float)StandardTimeLimitValue, _customOffset, _pluginState.TimeLimit.Duration);
                if (extended != _pluginState.TimeLimit.Duration)
                {
                    // The extended value is the custom limit's now, so it's put back like the one this wrote
                    _pluginState.TimeLimit.Duration = extended;
                    _writtenTimeLimit = timeLimit?.GetPrimitiveValue<float>() ?? _writtenTimeLimit;
                }
            }

            decimal remaining = timeRemaining;
            if (remaining > 1)
            {
                _logger.LogInformation("Time limit extended: {Remaining:0}s left.", remaining);
                timer = _plugin?.AddTimer((float)remaining, OnTimeLimitReached);
                return;
            }

            _logger.LogDebug("Time limit reached, triggering rotation.");
            _serverManager.TriggerRotation();
            DisableTimeLimit(restore: false);
        }

        // mp_timelimit counts from the match start, so a limit of so many seconds from now is that much after the time played.
        // Writing the seconds alone would end a match already longer than them at the next round.
        internal static float CustomTimeLimitMinutes(float played, float seconds)
        {
            return (Math.Max(0f, played) + seconds) / 60f;
        }

        // GG1MapChooser's "extend map" vote adds minutes to mp_timelimit: the custom limit's new length from its own start.
        // Unchanged when mp_timelimit is still what the custom limit wrote.
        internal static float ExtendedDuration(float timeLimitSeconds, float offset, float duration)
        {
            float extended = timeLimitSeconds - offset;
            return extended > duration + 1 ? extended : duration;
        }

        // Seconds of this match played, as mp_timelimit counts them. None in warmup, nor before the game rules are found.
        private float MatchPlayed()
        {
            if (_gameRules.WarmupRunning || _gameRules.GameStartTime <= 0)
                return 0f;
            return Math.Max(0f, Server.CurrentTime - _gameRules.GameStartTime);
        }

        // mp_timelimit as it was before the custom limit, unless something set it since: a cfg, an admin or a new map's mode
        private void RestoreTimeLimit()
        {
            if (_savedTimeLimit is not float saved)
                return;
            _savedTimeLimit = null;

            ConVar? cvar = ConVar.Find("mp_timelimit");
            if (cvar != null && Math.Abs(cvar.GetPrimitiveValue<float>() - _writtenTimeLimit) < 0.01f)
            {
                cvar.SetValue(saved);
                _logger.LogDebug("mp_timelimit put back to {Minutes}.", saved);
            }
        }

        // From mp_timelimit's time left. False, with nothing started, when it's 0 or its time is up.
        public bool EnableTimeLimit()
        {
            DisableTimeLimit();

            // Only enable if standard time isn't unlimited
            if (!StandardUnlimitedTime)
            {
                decimal remaining = TimeRemaining();

                if (remaining > 0)
                {
                    _pluginState.TimeLimit.CustomLimit = false;
                    _pluginState.TimeLimit.Enabled = true;

                    timer = _plugin?.AddTimer((float)remaining, OnTimeLimitReached);
                    _logger.LogDebug("Standard timer enabled. Remaining: {Remaining}s", remaining);
                    return true;
                }
                else
                {
                    _logger.LogDebug("Standard time limit calculated as 0 or less, not starting timer.");
                }
            }
            else
            {
                _logger.LogDebug("Standard mp_timelimit is 0, timer not enabled.");
            }
            return false;
        }

        // False, with nothing started, when the duration isn't above 0
        public bool EnableTimeLimit(float customDurationSeconds)
        {
            DisableTimeLimit();

             if (customDurationSeconds <= 0)
             {
                 _logger.LogWarning("Attempted to enable custom time limit with non-positive duration: {Seconds}s. Aborting.", customDurationSeconds);
                 return false;
             }

            _pluginState.TimeLimit.CustomLimit = true;
            _pluginState.TimeLimit.Enabled = true;
            _pluginState.TimeLimit.Duration = customDurationSeconds;
            _pluginState.TimeLimit.CustomStartTime = Server.CurrentTime;

            // The game ends the match on mp_timelimit too, and GG1MapChooser extends it, so it says when this limit ends
            LoadCvar();
            if (timeLimit != null)
            {
                _customOffset = MatchPlayed();
                _savedTimeLimit = timeLimit.GetPrimitiveValue<float>();
                _writtenTimeLimit = CustomTimeLimitMinutes(_customOffset, customDurationSeconds);
                timeLimit.SetValue(_writtenTimeLimit);
            }

            _logger.LogDebug("Starting custom timer for {Seconds} seconds.", customDurationSeconds);

            timer = _plugin?.AddTimer(customDurationSeconds, OnTimeLimitReached);
            return true;
        }

        // For the next load on this map (ReloadState): the limit counting down, and what it wrote over mp_timelimit to put back
        // when it ends. Null when there's neither.
        public ReloadState.TimeLimitSave? Save()
        {
            if (!_pluginState.TimeLimit.Enabled && _savedTimeLimit == null)
                return null;

            return new ReloadState.TimeLimitSave
            {
                Enabled = _pluginState.TimeLimit.Enabled,
                Custom = _pluginState.TimeLimit.CustomLimit,
                Duration = _pluginState.TimeLimit.Duration,
                StartTime = _pluginState.TimeLimit.CustomStartTime,
                Offset = _customOffset,
                SavedTimeLimit = _savedTimeLimit,
                WrittenTimeLimit = _writtenTimeLimit
            };
        }

        // Loaded again on the same map: the limit the last load had carries on, after this map's start turned it off. A custom
        // limit ends when it would have; mp_timelimit's own counts its time left again. One that ran out meanwhile isn't
        // started: the game ends the match on mp_timelimit, which still holds it.
        public void Resume(ReloadState.TimeLimitSave saved)
        {
            if (!_config.Commands.TimeLimit)
                return;

            if (saved.Enabled && saved.Custom)
            {
                float left = saved.SecondsLeft(Server.CurrentTime);
                if (left > 0)
                {
                    _pluginState.TimeLimit.CustomLimit = true;
                    _pluginState.TimeLimit.Enabled = true;
                    _pluginState.TimeLimit.Duration = saved.Duration;
                    _pluginState.TimeLimit.CustomStartTime = saved.StartTime;
                    timer = _plugin?.AddTimer(left, OnTimeLimitReached);
                    _logger.LogInformation("Time limit kept from the last load: {Seconds:0}s left.", left);
                }
            }
            else if (saved.Enabled)
            {
                // The time played needs the game rules, which this map's start looks up a second later
                _gameRules.SetGameRules();
                if (EnableTimeLimit())
                    _logger.LogInformation("Time limit kept from the last load: {Seconds:0}s left.", TimeRemaining());
            }

            // Last: EnableTimeLimit starts by putting back what an earlier limit wrote
            _customOffset = saved.Offset;
            _savedTimeLimit = saved.SavedTimeLimit;
            _writtenTimeLimit = saved.WrittenTimeLimit;
        }

        // Define event handlers
        public HookResult EventRoundAnnounceMatchStartHandler(EventRoundAnnounceMatchStart @event, GameEventInfo info)
        {
            _logger.LogDebug("EventRoundAnnounceMatchStart triggered.");
            DisableTimeLimit();
            return HookResult.Continue;
        }

        public HookResult EventGameEndHandler(EventGameEnd @event, GameEventInfo info)
        {
            _logger.LogDebug("EventGameEnd triggered. Disabling timer."); 
            DisableTimeLimit();
            return HookResult.Continue;
        }

        public HookResult EventPlayerDisconnectHandler(EventPlayerDisconnect @event, GameEventInfo info)
        {
            if (ServerExtensions.IsServerEmpty(@event.Userid))
            {
                _logger.LogDebug("Server is empty. Disabling timer.");
                DisableTimeLimit();
            }
            return HookResult.Continue;
        }
    }
}