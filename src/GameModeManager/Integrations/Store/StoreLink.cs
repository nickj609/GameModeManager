// Included libraries
using System.Collections;
using CounterStrikeSharp.API.Core;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // cs2-store's public API (capability cs2-store:api), found at run time: GameModeManager doesn't need it. Every member used
    // is in StoreMembers and checked once in its assembly; if an update changed one, that's logged once and Api() stays null,
    // so credits and the web panel's store turn off and nothing else does. Everything here is for a player who's on this
    // server, and on the game thread.
    public static class StoreLink
    {
        // Define class properties
        public const string Folder = "cs2-store";
        private static readonly PluginBinder Binder = new(StoreMembers.Contract);
        private static PluginBinding Members => Binder.Binding()!; // Api() returned the api, so the store's members were found

        // Define class methods
        // The store's API, or null when it isn't loaded or GameModeManager can't use its version. Asked for each time, so a
        // reload of the store is picked up
        public static object? Api()
        {
            if (!PanelPlugins.Loaded(Folder) || Binder.For(StoreMembers.Integration) is not PluginBinding members)
                return null;
            return PluginBinding.Capability(members.Read(StoreMembers.Capability, null));
        }

        // Why Api() is null when the store is there but changed, else null: for the web panel and css_gmm_status
        public static string? Problem() =>
            Binder.Binding() is PluginBinding members && !members.On(StoreMembers.Integration) ? $"GameModeManager can't use this {Folder}: {members.Status()}" : null;

        // For css_gmm_status
        public static string Status() =>
            Binder.Binding() is PluginBinding members ? $"found, {members.Status()}" : "not installed";

        // At load, so a changed member is logged then
        public static void Check() => Binder.Binding();

        public static string Database(object api) => Members.Call(StoreMembers.DatabaseString, api) as string ?? "";

        // -1 until the store has loaded the player
        public static int Credits(object api, CCSPlayerController player) => Members.Call(StoreMembers.GetCredits, api, player) is int credits ? credits : -1;
        public static void SetCredits(object api, CCSPlayerController player, int credits) => Members.Call(StoreMembers.SetCredits, api, player, credits);
        public static int Give(object api, CCSPlayerController player, int credits) => Members.Call(StoreMembers.GiveCredits, api, player, credits) is int now ? now : -1;

        // The store's "VipFlag": everything is theirs for free
        public static bool OwnsAll(object api, CCSPlayerController player) => Members.Call(StoreMembers.IsVip, api, player) is true;

        public static Dictionary<string, string>? Item(object api, string id) => Members.Call(StoreMembers.GetItem, api, id) as Dictionary<string, string>;

        // The store's own items, not copies: a change to one applies until the store is reloaded. None if the store changed this
        public static IEnumerable<Dictionary<string, string>> ItemsOfType(object api, string type) =>
            Binder.For(StoreMembers.Legs)?.Call(StoreMembers.ItemsByType, api, type) is List<KeyValuePair<string, Dictionary<string, string>>> items
                ? items.Select(item => item.Value) : Enumerable.Empty<Dictionary<string, string>>();

        public static bool Buy(object api, CCSPlayerController player, Dictionary<string, string> item) => Members.Call(StoreMembers.Purchase, api, player, item) is true;
        public static bool Equip(object api, CCSPlayerController player, Dictionary<string, string> item) => Members.Call(StoreMembers.Equip, api, player, item) is true;
        public static bool Sell(object api, CCSPlayerController player, Dictionary<string, string> item) => Members.Call(StoreMembers.Sell, api, player, item) is true;

        // Some item types answer false though it worked, so what's equipped is looked at instead
        public static void Unequip(object api, CCSPlayerController player, Dictionary<string, string> item) => Members.Call(StoreMembers.Unequip, api, player, item, true);

        public sealed record Owned(string Id, int Price, DateTime Until);

        public static List<Owned> Items(object api, CCSPlayerController player)
        {
            PluginBinding members = Members;
            return List(members.Call(StoreMembers.PlayerItems, api, player, null)).Select(item => new Owned(members.Read<string>(StoreMembers.ItemId, item) ?? "",
                members.Read(StoreMembers.ItemPrice, item) is int price ? price : 0, members.Read(StoreMembers.ItemExpires, item) is DateTime until ? until : DateTime.MinValue)).ToList();
        }

        public static List<string> Equipped(object api, CCSPlayerController player)
        {
            PluginBinding members = Members;
            return List(members.Call(StoreMembers.PlayerEquipment, api, player, null)).Select(item => members.Read<string>(StoreMembers.EquipmentId, item) ?? "").ToList();
        }

        public static void OnPurchase(object api, Action<CCSPlayerController, Dictionary<string, string>> handler, bool add)
        {
            if (Binder.For(StoreMembers.Integration)?.Event(StoreMembers.Purchased) is not { } purchase)
                return;
            if (add)
                purchase.AddEventHandler(api, handler);
            else
                purchase.RemoveEventHandler(api, handler);
        }

        private static IEnumerable<object> List(object? value) => value is IEnumerable list ? list.Cast<object>() : Enumerable.Empty<object>();
    }
}
