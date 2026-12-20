// Included libraries
using GameModeManager.Common;

// Declare namespace
namespace GameModeManager.Integrations.VIPCore
{
    // Define class
    // VIPCore's public API (capability vipcore:core) as VipCoreLink uses it, by exact signature. Not compiled against: the
    // "VipCoreApi" package on NuGet isn't VIPCore's own release, and VIPCore's assembly is only on servers that have it.
    public static class VipCoreMembers
    {
        // Define class properties
        private const string Api = "VipCoreApi.IVipCoreApi";

        public static readonly PluginMember Capability = PluginMember.Property(Api, "Capability", $"CounterStrikeSharp.API.Core.Capabilities.PluginCapability<{Api}>", isStatic: true);
        public static readonly PluginMember IsVip = PluginMember.Method(Api, "IsPlayerVip", "bool", new[] { "CounterStrikeSharp.API.Core.CCSPlayerController" });

        public static readonly PluginFeature Vips = new("VIPCore's VIPs buying VIP-only cs2-store items", Capability, IsVip);

        public static readonly PluginContract Contract = new("VIPCore", "VipCoreApi", "shared/VipCoreApi/VipCoreApi.dll", ContractSource.Server, Vips);
    }
}
