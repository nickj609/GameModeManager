// Included libraries
using GameModeManager.Common;

// Declare namespace
namespace GameModeManager.Integrations.MatchZy
{
    // Define class
    // MatchZy's state as MatchZyMatch reads it. MatchZy has no API inside the server, so these are its plugin's own fields;
    // made for MatchZy 0.9.3. Not bundled: tools/IntegrationCheck --server checks a server's copy.
    public static class MatchZyMembers
    {
        // Define class properties
        private const string Plugin = "MatchZy.MatchZy";

        public static readonly PluginMember MatchLive = PluginMember.Field(Plugin, "isMatchLive", "bool");
        public static readonly PluginMember MatchSetup = PluginMember.Field(Plugin, "isMatchSetup", "bool");
        public static readonly PluginMember Paused = PluginMember.Field(Plugin, "isPaused", "bool");
        public static readonly PluginMember Practice = PluginMember.Field(Plugin, "isPractice", "bool");
        public static readonly PluginMember Veto = PluginMember.Field(Plugin, "isVeto", "bool");
        public static readonly PluginMember PreVeto = PluginMember.Field(Plugin, "isPreVeto", "bool");
        public static readonly PluginMember KnifeRound = PluginMember.Field(Plugin, "isKnifeRequired", "bool");
        public static readonly PluginMember Playout = PluginMember.Field(Plugin, "isPlayOutEnabled", "bool");
        public static readonly PluginMember Whitelist = PluginMember.Field(Plugin, "isWhitelistRequired", "bool");
        public static readonly PluginMember ReadyUp = PluginMember.Field(Plugin, "readyAvailable", "bool");
        public static readonly PluginMember ReadyStatus = PluginMember.Field(Plugin, "playerReadyStatus", "Dictionary<int, bool>");

        // Without its live flag GameModeManager can't tell a live match, so it takes MatchZy to be running one: pauses and
        // restores go through MatchZy, whose own state stays right.
        public static readonly PluginFeature Live = new("telling whether a MatchZy match is live (pauses and restores go through MatchZy meanwhile)", MatchLive);
        public static readonly PluginFeature Series = new("leaving a loaded series' maps to MatchZy (rotation, the schedule and votes go on during one)", MatchSetup);
        public static readonly PluginFeature Pause = new("reading MatchZy's pause (the game's own is shown instead)", Paused);
        public static readonly PluginFeature Switches = new("the MatchZy page's switches", Practice, Veto, PreVeto, KnifeRound, Playout, Whitelist);
        public static readonly PluginFeature Ready = new("ready-up marks", ReadyUp, ReadyStatus);

        public static readonly PluginContract Contract = new("MatchZy", "MatchZy", "plugins/MatchZy/MatchZy.dll", ContractSource.Server, Live, Series, Pause, Switches, Ready);
    }
}
