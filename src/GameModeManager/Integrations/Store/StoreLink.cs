// Included libraries
using System.Collections;
using System.Reflection;
using CounterStrikeSharp.API.Core;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // cs2-store's public API (capability cs2-store:api) and VIPCore's (vipcore:core), found at run time: GameModeManager needs
    // neither. Everything here is for a player who's on this server, and on the game thread.
    public static class StoreLink
    {
        // Define class properties
        public const string Folder = "cs2-store";
        private static Type? _type;

        // Define class methods
        // The store's API, or null when it isn't loaded. Asked for each time, so a reload of the store is picked up
        public static object? Api()
        {
            if (!PanelPlugins.Loaded(Folder))
                return null;
            _type = Find("StoreApi", "IStoreApi");
            return Capability(_type, "Capability");
        }

        public static string Database(object api) => Call(api, "GetDatabaseString") as string ?? "";

        // -1 until the store has loaded the player
        public static int Credits(object api, CCSPlayerController player) => Call(api, "GetPlayerCredits", player) is int credits ? credits : -1;
        public static void SetCredits(object api, CCSPlayerController player, int credits) => Call(api, "SetPlayerCredits", player, credits);
        public static int Give(object api, CCSPlayerController player, int credits) => Call(api, "GivePlayerCredits", player, credits) is int now ? now : -1;

        // The store's "VipFlag": everything is theirs for free
        public static bool OwnsAll(object api, CCSPlayerController player) => Call(api, "IsPlayerVip", player) is true;

        public static Dictionary<string, string>? Item(object api, string id) => Call(api, "GetItem", id) as Dictionary<string, string>;
        public static bool Buy(object api, CCSPlayerController player, Dictionary<string, string> item) => Call(api, "Item_Purchase", player, item) is true;
        public static bool Equip(object api, CCSPlayerController player, Dictionary<string, string> item) => Call(api, "Item_Equip", player, item) is true;
        public static bool Sell(object api, CCSPlayerController player, Dictionary<string, string> item) => Call(api, "Item_Sell", player, item) is true;

        // Some item types answer false though it worked, so what's equipped is looked at instead
        public static void Unequip(object api, CCSPlayerController player, Dictionary<string, string> item) => Call(api, "Item_Unequip", player, item, true);

        public sealed record Owned(string Id, int Price, DateTime Until);

        public static List<Owned> Items(object api, CCSPlayerController player) =>
            List(Call(api, "GetPlayerItems", player, null)).Select(i => new Owned(Text(i, "UniqueId"), Read(i, "Price") is int price ? price : 0,
                Read(i, "DateOfExpiration") is DateTime until ? until : DateTime.MinValue)).ToList();

        public static List<string> Equipped(object api, CCSPlayerController player) =>
            List(Call(api, "GetPlayerEquipments", player, null)).Select(i => Text(i, "UniqueId")).ToList();

        public static void OnPurchase(object api, Action<CCSPlayerController, Dictionary<string, string>> handler, bool add)
        {
            EventInfo? purchase = _type?.GetEvent("OnPlayerPurchaseItem");
            if (add)
                purchase?.AddEventHandler(api, handler);
            else
                purchase?.RemoveEventHandler(api, handler);
        }

        // A VIP of VIPCore's, whatever the group
        public static bool VipCoreVip(CCSPlayerController player)
        {
            try
            {
                Type? type = PanelPlugins.Loaded("VIPCore") ? Find("VipCoreApi", "IVipCoreApi") : null;
                return Capability(type, "Capability") is { } api && type!.GetMethod("IsPlayerVip", new[] { typeof(CCSPlayerController) })?.Invoke(api, new object[] { player }) is true;
            }
            catch (TargetInvocationException)
            {
                return false;
            }
        }

        private static Type? Find(string assembly, string type) =>
            AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == assembly)?.GetExportedTypes().FirstOrDefault(t => t.Name == type);

        private static object? Capability(Type? type, string name)
        {
            object? capability = type?.GetField(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                ?? type?.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            return capability?.GetType().GetMethod("Get", Type.EmptyTypes)?.Invoke(capability, null);
        }

        private static object? Call(object api, string method, params object?[] arguments) =>
            (_type?.GetMethod(method) ?? throw new MissingMethodException("IStoreApi", method)).Invoke(api, arguments);

        private static IEnumerable<object> List(object? value) => value is IEnumerable list ? list.Cast<object>() : Enumerable.Empty<object>();
        private static object? Read(object item, string name) => item.GetType().GetProperty(name)?.GetValue(item);
        private static string Text(object item, string name) => Read(item, name) as string ?? "";
    }
}
