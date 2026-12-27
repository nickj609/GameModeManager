// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

// Declare namespace
namespace GameModeManager.Integrations.MatchZy
{
    // Define class
    // MatchZy (Kus's competitive and practice modes load it). While a MatchZy match is live, pauses and round restores go
    // through its own commands, so its pause tracking stays right: after a restore MatchZy pauses the match and its .unpause
    // works. MatchZy runs commands from the server console as an admin's. Outside a live match GameModeManager uses the
    // game's commands, as without MatchZy.
    // MatchZy has no API inside the server, so its state is read from its plugin's fields (MatchZyMembers), checked once for
    // each load of it. A field an update renamed is logged once, and only what needs it degrades: a live match is assumed
    // (MatchZy keeps its own state right), the game's pause is used, and switches show no ON/OFF.
    public static class MatchZyMatch
    {
        // Define class properties
        // MatchZy's own flag for its admin commands, so the MatchZy page asks for the same
        public const string Permission = "@css/config";

        // The running MatchZy's assembly: a new one each time Kus's mode cfgs load it
        private static readonly PluginBinder Binder = new(MatchZyMembers.Contract, () => LoadedPlugins.Find(LoadedPlugins.MatchZy)?.GetType().Assembly);

        public static bool Loaded => LoadedPlugins.IsLoaded(LoadedPlugins.MatchZy);

        // A MatchZy match is live (its isMatchLive): not warmup, practice or waiting for players to ready up. While MatchZy is
        // loaded and that can't be read, it's taken as live, so pauses and restores go through MatchZy.
        public static bool Live => Read(MatchZyMembers.Live, MatchZyMembers.MatchLive) ?? Loaded;

        // A match loaded into MatchZy (matchzy_loadmatch, Get5), from then until its last map is over: MatchZy picks and changes
        // its maps, so rotation, the schedule, votes and RTV wait. Not a pug or scrim, which is one map.
        public static bool Series => Read(MatchZyMembers.Series, MatchZyMembers.MatchSetup) ?? false;
        public static bool Practice => Read(MatchZyMembers.Switches, MatchZyMembers.Practice) ?? false;
        public static bool Veto => Read(MatchZyMembers.Switches, MatchZyMembers.Veto) == true || Read(MatchZyMembers.Switches, MatchZyMembers.PreVeto) == true;

        // Switches: null when they can't be read
        public static bool? KnifeRound => Read(MatchZyMembers.Switches, MatchZyMembers.KnifeRound);
        public static bool? Playout => Read(MatchZyMembers.Switches, MatchZyMembers.Playout);
        public static bool? Whitelist => Read(MatchZyMembers.Switches, MatchZyMembers.Whitelist);

        // MatchZy's pause, or null when it can't be read (callers show the game's)
        public static bool? Paused => Read(MatchZyMembers.Pause, MatchZyMembers.Paused);
        public static bool ReadyUp => Read(MatchZyMembers.Ready, MatchZyMembers.ReadyUp) ?? false; // Before the match, while players ready up

        // Define class methods
        // Whether MatchZy has this player as ready (its playerReadyStatus, by user id). False when it can't be read.
        public static bool IsReady(CCSPlayerController player)
        {
            if (player.UserId is not int userId || Value(MatchZyMembers.Ready, MatchZyMembers.ReadyStatus) is not IDictionary<int, bool> ready)
                return false;
            return ready.TryGetValue(userId, out bool isReady) && isReady;
        }

        // A command for the match, from the server console, which MatchZy takes as an admin's
        public static void Run(string command) => Server.ExecuteCommand(command);

        // A practice command, as that player: MatchZy uses where they stand (.bot) or applies it to them (.god)
        public static void RunAs(CCSPlayerController player, string command)
        {
            if (player.IsValid)
                player.ExecuteClientCommandFromServer(command);
        }

        public static void Pause() => Server.ExecuteCommand("css_forcepause");
        public static void Unpause() => Server.ExecuteCommand("css_forceunpause");

        // MatchZy names a round's backup by the rounds played before it, so round 1 is backup 0
        public static void Restore(int round) => Server.ExecuteCommand($"css_restore {Math.Max(0, round - 1)}");

        // The running MatchZy's fields as found, or null when it isn't loaded
        public static PluginBinding? Members() => Binder.Binding();

        // For css_gmm_status
        public static string Status() => Members() is PluginBinding members ? $"loaded, {members.Status()}" : "not loaded";

        // At load, so a changed field is logged then (MatchZy loaded later is checked when it's first asked about)
        public static void Check() => Binder.Binding();

        // A bool field of the loaded MatchZy: null when it isn't loaded or that feature's fields weren't found
        private static bool? Read(PluginFeature feature, PluginMember field) => Value(feature, field) is bool value ? value : null;

        private static object? Value(PluginFeature feature, PluginMember field)
        {
            IPlugin? plugin = LoadedPlugins.Find(LoadedPlugins.MatchZy);
            if (plugin == null || Binder.For(feature) is not PluginBinding members)
                return null;
            try
            {
                return members.Read(field, plugin);
            }
            catch (Exception)
            {
                // A reload in between: the next read binds the new copy
                return null;
            }
        }
    }
}
