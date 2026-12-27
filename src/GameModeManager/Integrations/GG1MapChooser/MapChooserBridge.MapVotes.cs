// Included libraries
using System.Text.Json.Nodes;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // GG1's map votes and map changes: extend and round-win votes, the next map, and what's happening now
    public partial class MapChooserBridge
    {
        // GG1 has these only in its config, but reads them while running. Set from mode cfgs (css_mapvote_extend,
        // css_mapvote_auto), so a mode can differ from GG1MapChooser.json. Applied again in Initialize: the first cfgs
        // run before GG1 is loaded.
        public void SetExtendInVote(bool enabled)
        {
            _extendConfigured ??= _gg1.ExtendInVote();
            _extendInVote = enabled;
            _gg1.SetExtendInVote(enabled);
        }

        public void SetAutoVote(bool enabled)
        {
            _autoVote = enabled;
            ApplyRoundVote();
        }

        // The automatic end-of-map vote: on unless this mode's cfg turned it off. GG1's own vote after enough round wins, and
        // MapChooserVote's on time or kills.
        public bool AutoVote => _autoVote != false;

        // What this mode's cfg set, for the next load on this map (ReloadState): the cfg doesn't run again. Null: nothing.
        public bool? AutoVoteSet => _autoVote;
        public bool? ExtendSet => _extendInVote;

        // Called from Plugin.Unload: GG1 runs on, and the next load reads what it finds there as GG1MapChooser.json's own
        public void Unload()
        {
            RestoreExtend();
            if (_roundVoteConfigured is bool configured)
                _gg1.SetRoundWinVote(configured);
        }

        private void RestoreExtend()
        {
            if (_extendInVote != null && _extendConfigured is bool configured)
                _gg1.SetExtendInVote(configured);
        }

        // A mode change: what the last mode's cfg set doesn't carry over. The new mode's cfg sets its own after css_gamemode.
        public void ResetVoteOptions()
        {
            RestoreExtend();
            _extendInVote = null;
            _autoVote = null;
            ApplyRoundVote();
        }

        // GG1's own vote after enough round wins. On means what GG1MapChooser.json says, and it's off on a map that ends with
        // a random mode, which has no map vote, and during a MatchZy series, whose next map is already picked. At each round's
        // start too: a series can be loaded at any time.
        public void ApplyRoundVote()
        {
            bool off = RandomModeDue() || MatchZyMatch.Series;
            if (_autoVote == null && !off && _roundVoteConfigured == null)
                return;

            _roundVoteConfigured ??= _gg1.RoundWinVote();
            _gg1.SetRoundWinVote(AutoVote && _roundVoteConfigured != false && !off);
        }

        // Changes to a map of the active pool
        public void ChangeToMap(IMap map)
        {
            Server.ExecuteCommand($"ggmap {map.Name}");
        }

        // A map change under way, by GameModeManager (ServerManager's hold and countdown) or by GG1
        public bool ChangeUnderWay => _pluginState.Game.MapHeld || _pluginState.Game.CountdownRunning || _gg1.MapChanging() == true;

        // Why no next map or mode can be set, and no vote on one started, now: the text for the admin, or null when nothing's in
        // the way. In a MatchZy series MatchZy changes to its own next map, and while the map changes GG1 drops the pick, or
        // forgets it on the new map.
        private string? Blocked() => Blocked(Available, MatchZyMatch.Series, VoteInProgress(), ChangeUnderWay);

        internal static string? Blocked(bool available, bool series, bool vote, bool changing) =>
            !available ? "admin.no-map-chooser"
            : series ? "vote.series"
            : vote ? "admin.vote-unavailable"
            : changing ? "general.validation.map-changing"
            : null;

        // GG1 answers nothing, so what it would refuse is refused here: also a map its list doesn't have (another mode's, or any
        // map while the pool is only modes). Without a pool of GameModeManager's, what GG1 has isn't known.
        public bool SetNextMap(IMap map)
        {
            if (Blocked() != null || _activePool?.ContainsKey(map.Name) == false)
                return false;

            Server.ExecuteCommand($"setnextmap {map.Name}");
            _events.RaiseNextMapSet(map.DisplayName);
            return true;
        }

        // Why SetNextMap or SetNextMode said no: the text for the admin, with the map or mode as {0}
        public string WhyNotNext => Blocked() ?? "admin.not-next";

        // Why StartMapVote or StartModeVote said no
        public string WhyNoVote => Blocked() ?? "admin.vote-unavailable";

        // Starts GG1's vote for the next map (changes at the end of the map), unless one ran or is running, MatchZy runs a series,
        // or the map is changing
        public bool StartMapVote()
        {
            if (Blocked() != null || NextMapChosen() || (ModesOnly ? ActivePoolMaps < 2 : _pluginState.Game.CurrentMode.MapSet.Count < 2))
                return false;

            _logger.LogInformation(ModesOnly ? "Starting GG1MapChooser end-of-map vote on modes" : "Starting GG1MapChooser end-of-map vote");
            Server.ExecuteCommand("ggmc_mapvote_start");
            return true;
        }

        // Changes to the map GG1's vote picked, or a random map from the current pool when there was no vote
        public void ChangeToNextMap()
        {
            Server.ExecuteCommand("ggmc_change_nextmap");
        }

        public void HideVotePanels(CCSPlayerController player)
        {
            _votePanels.HideVotePanels(player);
        }

        public bool? MapChanging()
        {
            return _gg1.MapChanging();
        }

        // A change GG1 started didn't come: it may start another. asked: the map GameModeManager asked it for, or null when it
        // was GG1's next map. That one is forgotten when it's the map that failed, else the next rotation would try it again.
        public void GiveUpMapChange(string? asked)
        {
            if (_gg1.MapChanging() != true)
                return;
            _gg1.EndMapChange();
            if (asked == null || asked == _gg1.NextMap())
                _gg1.ForgetNextMap();
        }

        // GG1's next map is a mode entry: its countdown ends in a mode change (MapChooserVote), not a map change
        public bool NextIsMode()
        {
            return _gg1.NextMap() is string key && IsModeEntry(key);
        }

        public bool VoteInProgress()
        {
            return _gg1.VoteInProgress();
        }

        public bool NextMapChosen()
        {
            return _gg1.NextMapChosen();
        }

        // What GG1 changes to next, as players see it: a map's display name, or a mode's name. Null when there's none yet.
        public string? NextMapName()
        {
            string? key = _gg1.NextMap();
            return key == null ? null : DisplayName(key);
        }

        // A GG1 pool entry as players see it: a map's display name, or a mode's name (a mode entry's key is the mode's name)
        public string DisplayName(string key)
        {
            return _pluginState.Game.Maps.TryGetValue(key, out IMap? map) ? map.DisplayName : key;
        }
    }
}
