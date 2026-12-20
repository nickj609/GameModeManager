// Included libraries
using GameModeManager.Integrations.GG1MapChooser;
using GameModeManager.Integrations.MatchZy;
using GameModeManager.Integrations.SimpleAdmin;
using GameModeManager.Integrations.Store;
using GameModeManager.Integrations.VIPCore;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // Every member GameModeManager uses in other plugins' code without compiling against it, for tools/IntegrationCheck and
    // the tests. Add a new integration's contract here.
    public static class PluginContracts
    {
        // Define class properties
        public static readonly IReadOnlyList<PluginContract> All = new[]
        {
            GG1Members.Contract,
            GG1Members.Api,
            PmmGG1Members.Contract,
            SimpleAdminMembers.Contract,
            SimpleAdminMembers.PanelContract,
            StoreMembers.Contract,
            VipCoreMembers.Contract,
            MatchZyMembers.Contract,
            CssMembers.Contract
        };
    }
}
