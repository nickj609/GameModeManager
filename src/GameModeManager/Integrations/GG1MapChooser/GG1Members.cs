// Included libraries
using GameModeManager.Common;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // The members of GG1MapChooser that GG1Internals uses, by feature. GG1Internals checks them when it first finds GG1, and
    // tools/IntegrationCheck checks them in the bundled DLL. Add a member here when starting to use one.
    // ggmcAPI (capability ggmc:api) is compiled against instead; it's listed so a server's copy can be checked too.
    public static class GG1Members
    {
        // Define class properties
        private const string Plugin = "MapChooser.MapChooser";
        private const string Player = "MapChooser.Player";
        private const string Config = "MapChooser.MCConfig";
        private const string Votes = "MapChooser.VoteSettings";
        private const string WinDraw = "MapChooser.WinDrawSettings";
        private const string MapInfo = "MapChooser.MapInfo";
        private const string ChangeTime = "MapChooser.SSMC_ChangeMapTime";
        private const string MenuMode = "MapChooser.MapChooser+MenuMode";
        private const string Controller = "CounterStrikeSharp.API.Core.CCSPlayerController";
        private const string CommandInfo = "CounterStrikeSharp.API.Modules.Commands.CommandInfo";
        private static readonly string[] None = Array.Empty<string>();

        // GG1's plugin, which its API object holds: everything below is reached from it
        public static readonly PluginMember MapChooser = PluginMember.Field("MapChooser.MCCoreAPI", "_mapChooser", Plugin);
        public static readonly PluginMember PluginConfig = PluginMember.Property(Plugin, "Config", Config);
        public static readonly PluginMember VoteSettings = PluginMember.Property(Config, "VoteSettings", Votes);
        public static readonly PluginMember WinDrawSettings = PluginMember.Property(Config, "WinDrawSettings", WinDraw);
        public static readonly PluginMember RoundEndMap = PluginMember.Field(Plugin, "_roundEndMap", "string");
        public static readonly PluginMember MapIsChanging = PluginMember.Field(Plugin, "MapIsChanging", "bool");
        public static readonly PluginMember NominatedMaps = PluginMember.Field(Plugin, "nominatedMaps", "List<string>");
        public static readonly PluginMember Players = PluginMember.Field(Plugin, "players", Player + "[]");
        public static readonly PluginMember ProposedMaps = PluginMember.Property(Player, "ProposedMaps", "string", writable: true);
        public static readonly PluginMember SelectedMaps = PluginMember.Property(Player, "selectedMaps", "List<string>");
        public static readonly PluginMember PlayedMaps = PluginMember.Field(Plugin, "_playedMaps", "List<string>");
        public static readonly PluginMember RecentlyNominated = PluginMember.Field(Plugin, "_recentlyNominatedMaps", "List<string>");
        public static readonly PluginMember ReloadMapcycle = PluginMember.Method(Plugin, "ReloadMapcycle", "bool", None);
        public static readonly PluginMember Nominate = PluginMember.Method(Plugin, "Nominate", "void", new[] { Controller, "string" });
        public static readonly PluginMember TryNominate = PluginMember.Method(Plugin, "TryNominate", "void", new[] { Controller, "string" });
        public static readonly PluginMember ActiveMapPool = PluginMember.Method(Plugin, "GetActiveMapPool", $"Dictionary<string, {MapInfo}>", None);
        public static readonly PluginMember RealClientCount = PluginMember.Method(Plugin, "GetRealClientCount", "int", new[] { "bool" }, isStatic: true);
        public static readonly PluginMember MinPlayers = PluginMember.Property(MapInfo, "MinPlayers", "int");
        public static readonly PluginMember MaxPlayers = PluginMember.Property(MapInfo, "MaxPlayers", "int");
        public static readonly PluginMember VoteMenuMode = PluginMember.Method(Plugin, "GetVoteMenuMode", MenuMode, None);
        public static readonly PluginMember BeginMapVote = PluginMember.Method(Plugin, "BeginMapVote", "void", new[] { Controller, "int", ChangeTime, MenuMode, "string" });
        public static readonly PluginMember ChangeNow = PluginMember.EnumValue(ChangeTime, "ChangeMapTime_Now");
        public static readonly PluginMember AllowNominate = PluginMember.Property(Votes, "AllowNominate", "bool");
        public static readonly PluginMember MapsInVote = PluginMember.Property(Votes, "MapsInVote", "int");
        public static readonly PluginMember RememberNominatedMaps = PluginMember.Property(Votes, "RememberNominatedMaps", "int");
        public static readonly PluginMember VotingTime = PluginMember.Property(Votes, "VotingTime", "int");
        public static readonly PluginMember ExtendMapInVote = PluginMember.Property(Votes, "ExtendMapInVote", "bool", writable: true);
        public static readonly PluginMember VoteDependsOnRoundWins = PluginMember.Property(WinDraw, "VoteDependsOnRoundWins", "bool", writable: true);
        public static readonly PluginMember MapMenuCommand = PluginMember.Method(Plugin, "MapMenuCommand", "void", new[] { Controller, CommandInfo });

        // What GameModeManager does with them. A feature whose member is missing is off; the rest keep working.
        public static readonly PluginFeature MapChange = new("holding players during GG1MapChooser's map change countdown", MapChooser, MapIsChanging);
        public static readonly PluginFeature NextMap = new("the next map (announcements, the API, the web panel)", MapChooser, RoundEndMap);
        public static readonly PluginFeature ModeNominations = new("nominating modes", MapChooser, TryNominate);
        public static readonly PluginFeature NominationRules = new("GG1MapChooser's nomination rules in GameModeManager's menus",
            MapChooser, PluginConfig, VoteSettings, AllowNominate, MapsInVote, RoundEndMap, NominatedMaps, ActiveMapPool, RealClientCount,
            MinPlayers, MaxPlayers, PlayedMaps, RememberNominatedMaps, RecentlyNominated);
        public static readonly PluginFeature ClosedMessage = new("GG1MapChooser's message when nominations are closed", MapChooser, Nominate);
        public static readonly PluginFeature ModeLimit = new("the limit of one nominated mode", MapChooser, NominatedMaps, Players, ProposedMaps);
        public static readonly PluginFeature ModeVote = new("the vote on modes",
            MapChooser, PluginConfig, VoteSettings, MapsInVote, VotingTime, Players, SelectedMaps, VoteMenuMode, BeginMapVote, ChangeNow);
        public static readonly PluginFeature Reload = new("using a new mode entry in the same frame", MapChooser, ReloadMapcycle);
        public static readonly PluginFeature VoteOptions = new("per-mode extend and round-win vote options",
            MapChooser, PluginConfig, VoteSettings, WinDrawSettings, ExtendMapInVote, VoteDependsOnRoundWins);
        public static readonly PluginFeature MapsCommand = new("hiding GG1MapChooser's own !maps menu", MapChooser, MapMenuCommand);

        public static readonly PluginContract Contract = new("GG1MapChooser", "GG1MapChooser", "plugins/GG1MapChooser/GG1MapChooser.dll", ContractSource.Bundle,
            MapChange, NextMap, ModeNominations, NominationRules, ClosedMessage, ModeLimit, ModeVote, Reload, VoteOptions, MapsCommand);

        // ggmcAPI, compiled against (GG1Api): the vote guard
        public static readonly PluginFeature VoteGuard = new("waiting for GG1MapChooser's votes",
            PluginMember.Method("MapChooserAPI.MCIAPI", "GGMC_IsVoteInProgress", "bool", None));

        public static readonly PluginContract Api = new("GG1MapChooser API", "ggmcAPI", "shared/ggmcAPI/ggmcAPI.dll", ContractSource.Bundle, VoteGuard);
    }
}
