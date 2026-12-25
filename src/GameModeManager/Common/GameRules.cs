// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Entities.Constants;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    public class GameRules : IPluginDependency<Plugin, Config>
    {
        // Define class properties
        private Plugin? _plugin; // Its timers stop when it unloads
        CCSGameRules? _gameRules = null;
        private CCSGameRulesProxy? _proxy;
        private bool _endRoundFailed; // The game's round-end function failed once: not offered again until a reload
        public float GameStartTime => Rules?.GameStartTime ?? 0;
        public bool WarmupRunning => Rules?.WarmupPeriod ?? false;
        public int TotalRoundsPlayed => Rules?.TotalRoundsPlayed ?? 0;
        public bool HasMatchStarted => Rules?.HasMatchStarted ?? false;
        public bool FreezePeriod => Rules?.FreezePeriod ?? false;
        public bool MatchPaused => Rules?.MatchWaitingForResume ?? false;
        public bool TimeoutRunning => Rules is CCSGameRules rules && (rules.TerroristTimeOutActive || rules.CTTimeOutActive);
        // Arms Race has no warmup of its own to start or schedule
        public static bool ArmsRace => ConVar.Find("game_mode")?.GetPrimitiveValue<int>() == 0 && ConVar.Find("game_type")?.GetPrimitiveValue<int>() == 1;
        public int MaxRounds => ConVar.Find("mp_maxrounds")?.GetPrimitiveValue<int>() ?? 0;

        // Ending this round wouldn't end the match: a match is running and it isn't the last round (mp_maxrounds 0 has no last one).
        // One-round modes (surf, bhop, deathmatch) set mp_maxrounds 1, so there ending the round would end the map.
        public bool CanEndRound => !_endRoundFailed && Rules != null && !WarmupRunning && (MaxRounds <= 0 || TotalRoundsPlayed + 1 < MaxRounds);

        // The game rules while their map's proxy entity is there, else null. They're freed with their map, so a timer that fires
        // around a map change, before SetGameRules finds the new map's, gets the defaults instead of reading freed memory.
        // Not looked up here: before the first map there's no entity system to search.
        private CCSGameRules? Rules => _proxy != null && _proxy.IsValid ? _gameRules : null;
        
        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;
            SetGameRulesAsync();
            plugin.RegisterEventHandler<EventRoundStart>(OnRoundStart);
            plugin.RegisterEventHandler<EventRoundAnnounceWarmup>(OnAnnounceWarmup);
        }

        // Define on map start behavior
        public void OnMapStart(string map)
        {
            SetGameRulesAsync();
        }

        // Ends the round now as a draw, like the endround command but without sv_cheats: nobody scores, players keep what they have
        // left, and it counts as a round played. False when it can't be done, or when the game's function wasn't found (after a
        // CS2 update, until CounterStrikeSharp's gamedata catches up).
        public bool EndRoundAsDraw()
        {
            if (!CanEndRound || Rules is not CCSGameRules rules)
                return false;
            try
            {
                float delay = ConVar.Find("mp_round_restart_delay")?.GetPrimitiveValue<float>() ?? 5f;
                rules.TerminateRound(delay, RoundEndReason.RoundDraw);
                return true;
            }
            catch (Exception)
            {
                _endRoundFailed = true;
                return false;
            }
        }

        // Define methods to set game rules
        public void SetGameRules()
        {
            _proxy = Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").FirstOrDefault();
            _gameRules = _proxy?.GameRules;
        }

        // Moves the round's start later, so its clock stands still for that long (Freeze players). Not in warmup or freeze time,
        // where there's no round clock to hold. Like PMM_GG1MapChooser's freeze time extension.
        public void HoldRoundClock(float seconds)
        {
            if (Rules is not CCSGameRules rules || WarmupRunning || FreezePeriod)
                return;
            rules.RoundStartTime += seconds;
            Utilities.SetStateChanged(_proxy!, "CCSGameRulesProxy", "m_pGameRules");
        }
        public void SetGameRulesAsync()
        {
            _gameRules = null;
            _plugin?.AddTimer(1.0F, () =>
            {
                SetGameRules();
            });
        }

        // Define event handlers
        public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
        {
            SetGameRules();
            return HookResult.Continue;
        }

        public HookResult OnAnnounceWarmup(EventRoundAnnounceWarmup @event, GameEventInfo info)
        {
            SetGameRules();
            return HookResult.Continue;
        }
    }
}