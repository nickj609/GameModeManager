// Included libraries
using GameModeManager.Common;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // The members of PMM_GG1MapChooser (the vote panel bridge) that PmmGG1Internals uses, by feature. Checked when the bridge
    // is first found, and by tools/IntegrationCheck in the bundled DLL.
    public static class PmmGG1Members
    {
        // Define class properties
        private const string Bridge = "PMM_GG1MapChooser.Plugin";
        private const string Vote = "PMM_GG1MapChooser.Plugin+MapVote";
        private const string Config = "PMM_GG1MapChooser.BridgeConfig";
        private const string Entry = "PMM_GG1MapChooser.MapEntry";
        private const string Controller = "CounterStrikeSharp.API.Core.CCSPlayerController";

        public static readonly PluginMember Instance = PluginMember.Field(Bridge, "Instance", Bridge, isStatic: true);
        public static readonly PluginMember ForgetSlot = PluginMember.Method(Bridge, "HudForgetSlot", "void", new[] { "int" });
        public static readonly PluginMember HideVoteFor = PluginMember.Method(Bridge, "HideVoteFor", "void", new[] { Controller });
        public static readonly PluginMember PanelClass = PluginMember.Method(Bridge, "PClass", "void", new[] { Controller, "string", "string", "bool" });
        public static readonly PluginMember CurrentVote = PluginMember.Field(Bridge, "_vote", Vote);
        public static readonly PluginMember Viewers = PluginMember.Field(Vote, "Viewers", "HashSet<int>");
        public static readonly PluginMember BridgeConfig = PluginMember.Property(Bridge, "Config", Config);
        public static readonly PluginMember Maps = PluginMember.Property(Config, "Maps", $"Dictionary<string, {Entry}>");
        public static readonly PluginMember NewEntry = PluginMember.Constructor(Entry);
        public static readonly PluginMember Title = PluginMember.Property(Entry, "Title", "string", writable: true);
        public static readonly PluginMember Badge = PluginMember.Property(Entry, "Badge", "string", writable: true);

        // A vote panel is hidden only when the bridge's vote and its viewers can be read: without them a live vote's panel
        // could be hidden too
        public static readonly PluginFeature StalePanels = new("hiding a vote panel left on screen after a reconnect",
            Instance, ForgetSlot, HideVoteFor, PanelClass, CurrentVote, Viewers);
        public static readonly PluginFeature ModeBadges = new("the MODE badge on modes in votes", Instance, BridgeConfig, Maps, NewEntry, Title, Badge);

        public static readonly PluginContract Contract = new("PMM_GG1MapChooser", "PMM_GG1MapChooser", "plugins/PMM_GG1MapChooser/PMM_GG1MapChooser.dll",
            ContractSource.Bundle, StalePanels, ModeBadges);
    }
}
