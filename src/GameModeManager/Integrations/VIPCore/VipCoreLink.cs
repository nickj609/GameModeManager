// Included libraries
using System.Reflection;
using CounterStrikeSharp.API.Core;

// Declare namespace
namespace GameModeManager.Integrations.VIPCore
{
    // Define class
    // VIPCore's public API (capability vipcore:core), found at run time: whether a player is one of its VIPs, for cs2-store's
    // VIP-only items. Its members are in VipCoreMembers and checked once in its assembly; if an update changed one, that's
    // logged once and only VIPCore's VIPs stop counting (Store.VipFlag and staff still do).
    public static class VipCoreLink
    {
        // Define class properties
        public const string Folder = "VIPCore";
        private static readonly PluginBinder Binder = new(VipCoreMembers.Contract);

        // Define class methods
        // A VIP of VIPCore's, whatever the group. False when VIPCore isn't loaded.
        public static bool IsVip(CCSPlayerController player)
        {
            try
            {
                if (!PanelPlugins.Loaded(Folder) || Binder.For(VipCoreMembers.Vips) is not PluginBinding members)
                    return false;
                return PluginBinding.Capability(members.Read(VipCoreMembers.Capability, null)) is { } api && members.Call(VipCoreMembers.IsVip, api, player) is true;
            }
            catch (TargetInvocationException)
            {
                return false;
            }
        }

        // For css_gmm_status
        public static string Status() =>
            Binder.Binding() is PluginBinding members ? $"found, {members.Status()}" : "not installed";

        // At load, so a changed member is logged then
        public static void Check() => Binder.Binding();
    }
}
