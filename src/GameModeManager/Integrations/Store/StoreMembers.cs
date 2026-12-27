// Included libraries
using GameModeManager.Common;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // cs2-store's public API (capability cs2-store:api) as StoreLink uses it, by exact signature. It isn't compiled against:
    // the "StoreAPI" package on NuGet belongs to another store plugin, and cs2-store's own assembly is only on servers that
    // have it (tools/IntegrationCheck --server checks it there). Any change to its credits and items turns the integration off;
    // the list of items by type is only for hiding agents' legs.
    public static class StoreMembers
    {
        // Define class properties
        private const string Api = "StoreApi.IStoreApi";
        private const string Item = "StoreApi.Store+Store_Item";
        private const string Equipment = "StoreApi.Store+Store_Equipment";
        private const string Controller = "CounterStrikeSharp.API.Core.CCSPlayerController";
        private const string Details = "Dictionary<string, string>";

        public static readonly PluginMember Capability = PluginMember.Field(Api, "Capability", $"CounterStrikeSharp.API.Core.Capabilities.PluginCapability<{Api}>", isStatic: true);
        public static readonly PluginMember Purchased = PluginMember.Event(Api, "OnPlayerPurchaseItem", $"Action<{Controller}, {Details}>");
        public static readonly PluginMember DatabaseString = PluginMember.Method(Api, "GetDatabaseString", "string", Array.Empty<string>());
        public static readonly PluginMember GetCredits = PluginMember.Method(Api, "GetPlayerCredits", "int", new[] { Controller });
        public static readonly PluginMember SetCredits = PluginMember.Method(Api, "SetPlayerCredits", "int", new[] { Controller, "int" });
        public static readonly PluginMember GiveCredits = PluginMember.Method(Api, "GivePlayerCredits", "int", new[] { Controller, "int" });
        public static readonly PluginMember IsVip = PluginMember.Method(Api, "IsPlayerVip", "bool", new[] { Controller });
        public static readonly PluginMember GetItem = PluginMember.Method(Api, "GetItem", Details, new[] { "string" });
        public static readonly PluginMember ItemsByType = PluginMember.Method(Api, "GetItemsByType", $"List<KeyValuePair<string, {Details}>>", new[] { "string" });
        public static readonly PluginMember Purchase = PluginMember.Method(Api, "Item_Purchase", "bool", new[] { Controller, Details });
        public static readonly PluginMember Equip = PluginMember.Method(Api, "Item_Equip", "bool", new[] { Controller, Details });
        public static readonly PluginMember Unequip = PluginMember.Method(Api, "Item_Unequip", "bool", new[] { Controller, Details, "bool" });
        public static readonly PluginMember Sell = PluginMember.Method(Api, "Item_Sell", "bool", new[] { Controller, Details });
        public static readonly PluginMember PlayerItems = PluginMember.Method(Api, "GetPlayerItems", $"List<{Item}>", new[] { Controller, "string" });
        public static readonly PluginMember PlayerEquipment = PluginMember.Method(Api, "GetPlayerEquipments", $"List<{Equipment}>", new[] { Controller, "string" });
        public static readonly PluginMember ItemId = PluginMember.Property(Item, "UniqueId", "string");
        public static readonly PluginMember ItemPrice = PluginMember.Property(Item, "Price", "int");
        public static readonly PluginMember ItemExpires = PluginMember.Property(Item, "DateOfExpiration", "DateTime");
        public static readonly PluginMember EquipmentId = PluginMember.Property(Equipment, "UniqueId", "string");

        public static readonly PluginFeature Integration = new("cs2-store's credits and items (earning credits, the web panel's store)",
            Capability, Purchased, DatabaseString, GetCredits, SetCredits, GiveCredits, IsVip, GetItem, Purchase, Equip, Unequip, Sell,
            PlayerItems, PlayerEquipment, ItemId, ItemPrice, ItemExpires, EquipmentId);

        public static readonly PluginFeature Legs = new("hiding agents' legs in a mode (css_store_hidelegs)", ItemsByType);

        public static readonly PluginContract Contract = new("cs2-store", "StoreApi", "shared/StoreApi/StoreApi.dll", ContractSource.Server, Integration, Legs);
    }
}
