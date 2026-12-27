// Included libraries
using GameModeManager.Common;

// Declare namespace
namespace GameModeManager.Integrations.SimpleAdmin
{
    // Define class
    // CS2-SimpleAdmin's public API (capability simpleadmin:api) as GameModeManager uses it, by exact signature: it isn't
    // compiled against, because CS2-SimpleAdmin ships no package to build with, and its API's assembly is only on servers
    // that have it. Also PMM_SimpleAdmin's members for the admin panel's arrows. Neither is bundled, so
    // tools/IntegrationCheck checks them with --server.
    public static class SimpleAdminMembers
    {
        // Define class properties
        private const string Api = "CS2_SimpleAdminApi.ICS2_SimpleAdminApi";
        private const string Controller = "CounterStrikeSharp.API.Core.CCSPlayerController";
        private static readonly string[] None = Array.Empty<string>();

        public static readonly PluginMember Capability = PluginMember.Field(Api, "PluginCapability", $"CounterStrikeSharp.API.Core.Capabilities.PluginCapability<{Api}>", isStatic: true);
        public static readonly PluginMember Ready = PluginMember.Event(Api, "OnSimpleAdminReady", "Action");
        public static readonly PluginMember RegisterCategory = PluginMember.Method(Api, "RegisterMenuCategory", "void", new[] { "string", "string", "string", "object" });
        public static readonly PluginMember RegisterMenu = PluginMember.Method(Api, "RegisterMenu", "void",
            new[] { "string", "string", "string", $"Func<{Controller}, CS2_SimpleAdminApi.MenuContext, object>", "string", "string", "object" });
        public static readonly PluginMember UnregisterMenu = PluginMember.Method(Api, "UnregisterMenu", "void", new[] { "string", "string" });
        public static readonly PluginMember CreateMenu = PluginMember.Method(Api, "CreateMenuWithBack", "object", new[] { "string", "string", Controller });
        public static readonly PluginMember AddOption = PluginMember.Method(Api, "AddMenuOption", "void", new[] { "object", "string", $"Action<{Controller}>", "bool", "string" });
        public static readonly PluginMember AddSubMenu = PluginMember.Method(Api, "AddSubMenu", "void", new[] { "object", "string", $"Func<{Controller}, object>", "bool", "string" });
        public static readonly PluginMember OpenMenu = PluginMember.Method(Api, "OpenMenu", "void", new[] { "object", Controller });
        public static readonly PluginMember LogCommand = PluginMember.Method(Api, "LogCommand", "void", new[] { Controller, "string" });
        public static readonly PluginMember ConnectionString = PluginMember.Method(Api, "GetConnectionString", "string", None);
        public static readonly PluginMember ServerAddress = PluginMember.Method(Api, "GetServerAddress", "string", None);

        public static readonly PluginFeature Section = new("the Manage game section in CS2-SimpleAdmin's menu",
            Capability, Ready, RegisterCategory, RegisterMenu, UnregisterMenu, CreateMenu, AddOption, AddSubMenu, OpenMenu, LogCommand);
        public static readonly PluginFeature Database = new("reading CS2-SimpleAdmin's database settings from its API (its config file is read instead)",
            Capability, ConnectionString);
        // Its address for this server is the one it keeps in sa_servers, which each ban points to: the panel matches the two
        public static readonly PluginFeature Origin = new("telling the panel which server a ban came from (appeals go to that server's staff)",
            Capability, ServerAddress);

        public static readonly PluginContract Contract = new("CS2-SimpleAdmin", "CS2-SimpleAdminApi", "shared/CS2-SimpleAdminApi/CS2-SimpleAdminApi.dll",
            ContractSource.Server, Section, Database, Origin);

        // PMM_SimpleAdmin learns which rows open a page from clicks; GameModeManager tells it about its own, with its key
        private const string Panel = "PMM_SimpleAdmin.Plugin";
        public static readonly PluginMember PanelInstance = PluginMember.Field(Panel, "Instance", Panel, isStatic: true);
        public static readonly PluginMember Arrows = PluginMember.Field(Panel, "_arrows", "Dictionary<string, bool>");
        public static readonly PluginMember ArrowKey = PluginMember.Method(Panel, "ArrowKey", "string",
            new[] { "string", "CounterStrikeSharp.API.Modules.Menu.ChatMenuOption" }, isStatic: true);

        public static readonly PluginFeature RowArrows = new("arrows on GameModeManager's rows before their first click", PanelInstance, Arrows, ArrowKey);

        public static readonly PluginContract PanelContract = new("PMM_SimpleAdmin", "PMM_SimpleAdmin", "plugins/PMM_SimpleAdmin/PMM_SimpleAdmin.dll",
            ContractSource.Server, RowArrows);
    }
}
