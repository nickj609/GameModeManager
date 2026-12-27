// Included libraries
using MenuManager;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Timers;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // GG1 starts its end-of-map vote on round-limited matches by itself (WinDrawSettings);
    // this starts it for matches that end on the time limit (surf, KZ, deathmatch ...) or on arms race kills.
    public class MapChooserVote : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private GameRules _gameRules;
        private Config _config = new();
        private PluginState _pluginState;
        private MapChooserBridge _mapChooser;
        private ServerManager _serverManager;
        private TimeLimitManager _timeLimitManager;
        private StringLocalizer _localizer;

        // Define class constructor
        public MapChooserVote(GameRules gameRules, PluginState pluginState, MapChooserBridge mapChooser, TimeLimitManager timeLimitManager, ServerManager serverManager, StringLocalizer localizer)
        {
            _localizer = localizer;
            _gameRules = gameRules;
            _mapChooser = mapChooser;
            _pluginState = pluginState;
            _serverManager = serverManager;
            _timeLimitManager = timeLimitManager;
        }

        // Define class properties
        private Timer? _timer;
        private bool _started;

        private ConVar? _gameType;
        private ConVar? _gameMode;
        private bool ArmsRace => _gameMode?.GetPrimitiveValue<int>() == 0 && _gameType?.GetPrimitiveValue<int>() == 1;

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;
            plugin.AddCommand("css_mapvote_auto", "Automatic end-of-map vote for this mode. Usage: css_mapvote_auto <true|false>", OnAutoVoteCommand);
            plugin.AddCommand("css_mapvote_extend", "Extend option in map votes for this mode. Usage: css_mapvote_extend <true|false>", OnExtendCommand);

            // The names 1.0.x used, which mode cfgs still run
            plugin.AddCommand("css_rtv_end_of_map_vote", "Same as css_mapvote_auto.", OnAutoVoteCommand);
            plugin.AddCommand("css_rtv_extend", "Same as css_mapvote_extend.", OnExtendCommand);
            plugin.AddCommand("css_rtv_start_vote", "Starts the end-of-map vote.", OnStartVoteCommand);

            plugin.Listen("host_workshop_map", OnWorkshopMapCommand);
            plugin.RegisterEventHandler<EventRoundStart>(OnRoundStart);
            plugin.RegisterEventHandler<EventPlayerConnectFull>(OnPlayerConnectFull);
            plugin.RegisterEventHandler<EventPlayerDeath>(OnPlayerDeath);
            plugin.RegisterEventHandler<EventRoundAnnounceMatchStart>(OnMatchStart);
        }

        // Define on map start behavior
        public void OnMapStart(string map)
        {
            // It stopped with the last map (STOP_ON_MAPCHANGE), and CounterStrikeSharp may have given its handle to a new timer
            _timer = null;
            _started = false;
            _gameMode = ConVar.Find("game_mode");
            _gameType = ConVar.Find("game_type");

            // Loaded in the middle of a map: a mode played as one long round (surf, deathmatch) has no other round start on it
            if (_pluginState.ResumingMap)
                WatchTimeLimit();
        }

        // Define class methods
        // One check per second while the map has a time limit
        private void WatchTimeLimit()
        {
            if (_timer != null || _config.MapChooser.TriggerSecondsBeforeEnd <= 0)
                return;

            _timer = _plugin?.AddTimer(1.0f, () =>
            {
                if (!_mapChooser.AutoVote || _gameRules.WarmupRunning || _timeLimitManager.UnlimitedTime())
                    return;

                var remaining = _timeLimitManager.TimeRemaining();
                // A GG1 "extend map" result moved the end: vote again when the new end comes near
                if (remaining > _config.MapChooser.TriggerSecondsBeforeEnd)
                    _started = false;
                else if (remaining > 0)
                    Start();
            }, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
        }

        private void Start()
        {
            // MatchZy picks the next map of a series itself. While the map changes a vote is refused, and it isn't counted as
            // started: the change can still fail.
            if (_started || MatchZyMatch.Series || _mapChooser.ChangeUnderWay)
                return;

            _started = true;

            // An admin picked the next map or mode already, which goes first (ServerManager.TriggerRotation)
            if (_mapChooser.NextMapChosen())
                return;

            // ModeVote "random": the end of this map changes to a random mode, so a map vote would be for nothing
            if (_mapChooser.RandomModeDue())
            {
                PlayerFeedback.SendAll(_localizer, "notify.nextmode", MenuNotice.Success, "rotation.mode-next");
                return;
            }
            _mapChooser.StartMapVote();
        }

        // Define command handlers
        [CommandHelper(minArgs: 1, usage: "<true|false>", whoCanExecute: CommandUsage.SERVER_ONLY)]
        public void OnAutoVoteCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (bool.TryParse(command.ArgByIndex(1), out bool enabled))
                _mapChooser.SetAutoVote(enabled);
        }

        [CommandHelper(minArgs: 1, usage: "<true|false>", whoCanExecute: CommandUsage.SERVER_ONLY)]
        public void OnExtendCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (bool.TryParse(command.ArgByIndex(1), out bool enabled))
                _mapChooser.SetExtendInVote(enabled);
        }

        [CommandHelper(whoCanExecute: CommandUsage.SERVER_ONLY)]
        public void OnStartVoteCommand(CCSPlayerController? player, CommandInfo command)
        {
            _mapChooser.StartMapVote();
        }

        // Define event handlers
        // GG1 runs host_workshop_map when a vote's winner is a workshop map. A mode entry isn't one: change the mode
        // instead. GG1 has already counted down, so no second delay.
        private HookResult OnWorkshopMapCommand(CCSPlayerController? player, CommandInfo command)
        {
            var mode = _mapChooser.FindModeEntry(command.ArgByIndex(1));
            if (mode == null)
                return HookResult.Continue;

            Server.NextFrame(() => _serverManager.ChangeMode(mode, 0));
            return HookResult.Handled;
        }

        // Clears a vote panel left on screen by a reconnect: straight away, and again in case the player's game wasn't ready yet
        private HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo info)
        {
            var player = @event.Userid;
            if (player == null || !player.IsValid || player.IsBot)
                return HookResult.Continue;

            _mapChooser.HideVotePanels(player);
            _plugin?.AddTimer(2.0f, () =>
            {
                if (player.IsValid)
                    _mapChooser.HideVotePanels(player);
            }, TimerFlags.STOP_ON_MAPCHANGE);
            return HookResult.Continue;
        }

        private HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
        {
            _mapChooser.ApplyRoundVote();
            WatchTimeLimit();
            return HookResult.Continue;
        }

        // The map that ends with a mode change says so when its match starts
        private HookResult OnMatchStart(EventRoundAnnounceMatchStart @event, GameEventInfo info)
        {
            if (_mapChooser.RandomModeDue())
                PlayerFeedback.SendAll(_localizer, "notify.nextmode", MenuNotice.Success, "rotation.mode-next");
            else if (_mapChooser.ModesOnly)
                PlayerFeedback.SendAll(_localizer, "notify.nextmode", MenuNotice.Success, "rotation.mode-vote-next");
            return HookResult.Continue;
        }

        // Arms race moves players up the weapons by their kills, so the leader is whoever has the most. Read a frame later, so
        // this kill is counted whichever order the game updates the stats and sends the event in.
        private HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
        {
            if (!_mapChooser.AutoVote || _started || !ArmsRace || _config.MapChooser.TriggerKillsBeforeEnd <= 0 || _gameRules.WarmupRunning)
                return HookResult.Continue;

            Server.NextFrame(() =>
            {
                var kills = PlayerExtensions.ValidPlayers(true).Select(p => p.ActionTrackingServices?.MatchStats?.Kills ?? 0);
                if (LeaderReached(kills, _config.MapChooser.TriggerKillsBeforeEnd))
                    Start();
            });
            return HookResult.Continue;
        }

        // Whether the most kills anyone has reached the trigger. Not the top scorer's kills: the score also counts assists
        // and other points, so the top scorer can have fewer kills than the leader.
        internal static bool LeaderReached(IEnumerable<int> kills, int needed) => needed > 0 && kills.Any(count => count >= needed);
    }
}
