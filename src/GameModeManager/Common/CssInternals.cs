// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Plugin;
using CounterStrikeSharp.API.Core.Plugin.Host;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // The one place that reads CounterStrikeSharp's private lists (CssMembers): loaded plugins, admins, groups. Checked once,
    // when GameModeManager loads: CounterStrikeSharp's own code doesn't change while the server runs.
    public static class CssInternals
    {
        // Define class properties
        private static PluginBinding? _binding;

        public static PluginBinding Binding => _binding ??= new PluginBinding(CssMembers.Contract, typeof(Application).Assembly, CounterStrikeSharp.API.Api.GetVersionString());

        // Define class methods
        // At load: one log line for each member a CounterStrikeSharp update changed
        public static void Check(ILogger logger)
        {
            Binding.Log(logger);
        }

        // The plugins CounterStrikeSharp knows, whatever their state. Null when its plugin manager can't be read.
        public static List<PluginContext>? PluginContexts()
        {
            if (!Binding.On(CssMembers.Plugins))
                return null;
            try
            {
                return (Binding.Read(CssMembers.PluginManager, Application.Instance) as IPluginManager)?.GetLoadedPlugins().ToList();
            }
            catch (Exception)
            {
                return null;
            }
        }

        // AdminManager's admins and groups (its private dictionaries), or null when they can't be read
        public static System.Collections.IDictionary? Admins() => AdminList(CssMembers.Admins);
        public static System.Collections.IDictionary? Groups() => AdminList(CssMembers.Groups);

        private static System.Collections.IDictionary? AdminList(PluginMember member) =>
            Binding.On(CssMembers.AdminLists) ? Binding.Read(member, null) as System.Collections.IDictionary : null;
    }
}
