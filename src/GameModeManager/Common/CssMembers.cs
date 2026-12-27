// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // CounterStrikeSharp's private members that CssInternals and PluginBinding read: it has no public way to list loaded
    // plugins, admins or groups, or to ask a reloaded plugin's new copy for its API. CI checks them in the CounterStrikeSharp package GameModeManager builds against.
    public static class CssMembers
    {
        // Define class properties
        private const string AdminManager = "CounterStrikeSharp.API.Modules.Admin.AdminManager";

        public static readonly PluginMember PluginManager = PluginMember.Field("CounterStrikeSharp.API.Core.Application", "_pluginManager",
            "CounterStrikeSharp.API.Core.Plugin.Host.IPluginManager");
        public static readonly PluginMember Admins = PluginMember.Field(AdminManager, "Admins",
            "Dictionary<CounterStrikeSharp.API.Modules.Entities.SteamID, CounterStrikeSharp.API.Modules.Admin.AdminData>", isStatic: true);
        public static readonly PluginMember Groups = PluginMember.Field(AdminManager, "Groups",
            "Dictionary<string, CounterStrikeSharp.API.Modules.Admin.AdminGroupData>", isStatic: true);

        // On the open generic type, so CI can check it: PluginBinding.Capability reads it from the capability's own type
        public static readonly PluginMember Providers = PluginMember.Field("CounterStrikeSharp.API.Core.Capabilities.PluginCapability`1", "Providers",
            "Dictionary<string, List<Func<T>>>", isStatic: true);

        public static readonly PluginFeature Plugins = new("finding loaded plugins (MatchZy, SharpTimer, cs2-store, VIPCore, settings' requires and conflicts, the web panel's plugin list)",
            PluginManager);
        public static readonly PluginFeature AdminLists = new("the web panel's admin and group lists", Admins, Groups);
        public static readonly PluginFeature Capabilities = new("using another plugin's new copy after a reload", Providers);

        public static readonly PluginContract Contract = new("CounterStrikeSharp", "CounterStrikeSharp.API", "api/CounterStrikeSharp.API.dll",
            ContractSource.CounterStrikeSharp, Plugins, AdminLists, Capabilities);
    }
}
