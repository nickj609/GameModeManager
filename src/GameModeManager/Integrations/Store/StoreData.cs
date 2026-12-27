// Included libraries
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // cs2-store for the web panel's Store page (Panel.Store). Buying, equipping and selling go through the store's own API, for
    // the person signed in to the panel, while they're on this server: the store keeps credits in memory then and would write
    // over a change in its database. For someone who isn't here, their credits and items are read from that database.
    public sealed partial class StoreData : PluginDataSource
    {
        // Define class properties
        public override string Id => "store";
        public override string Name => "cs2-store";
        public override string Folder => StoreLink.Folder;
        public override string? ProbeTable => _setup.Players;
        public override List<PanelDataList> Lists { get; } = new();   // Nothing for staff: players use their own

        // What the page sells: looks, kept once bought, agents among them. Not offered: weapon models (customweapon), and what changes
        // the game or is used up on the spot (weapon, health, armor, speed, gravity, godmode, respawn, bunnyhop ...)
        private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
        {
            "trail", "grenadetrail", "tracer", "smoke", "coloredskin", "equipment", "wings", "playerskin", "chatcolor", "namecolor", "scoretag", "chattag"
        };

        private sealed record Setup(string Players, string Items, string Equipped, bool Selling, double SellRatio, string FreeFlag);
        private sealed record Item(string Id, string Name, string Category, string Type, int Price, string Team, long Lasts, bool VipOnly, bool Hidden, string Flag, List<string> Gates, string Value, string Image);
        private sealed record Mine(long Credits, bool Here, bool? Vip, bool OwnsAll, List<StoreLink.Owned> Items, List<string> Equipped, Dictionary<string, string?> Earn);

        private volatile Setup _setup = new("store_players", "store_items", "store_equipments", true, 0, "");
        private (DateTime Written, List<Item> Items)? _catalog;   // Game thread only
        private string _vipFlag = "";

        // Define class methods
        public override DataQuery? Query(string list, string filter, string search) => null;

        public void Use(StoreSettings settings)
        {
            _vipFlag = settings.VipFlag;
            _missions = settings.MissionCredits;
        }

        public override (PluginDatabase? Database, string? Problem) Connect()
        {
            const string file = "configs/plugins/cs2-store/config.toml";
            string path = Path.Combine(PluginDatabase.CssRoot, file);
            string config = File.Exists(path) ? File.ReadAllText(path) : "";
            _setup = new Setup(Table(config, "StorePlayersName", "store_players"), Table(config, "StoreItemsName", "store_items"), Table(config, "StoreEquipments", "store_equipments"),
                Setting(config, "EnableSelling") != "false",
                double.TryParse(Setting(config, "SellRatio"), NumberStyles.Float, CultureInfo.InvariantCulture, out double ratio) ? ratio : 0,
                Setting(config, "VipFlag") ?? "");
            _earning = ReadEarning(config);
            if (StoreLink.Api() is not { } api)
                return (null, StoreLink.Problem() ?? $"{Name}'s API can't be reached. Check that shared/StoreApi is installed.");
            return PluginDatabase.FromConnectionString(StoreLink.Database(api)) is { } database ? (database, null) : (null, $"{Name} has no database yet. Set it in {file}.");
        }

        // One value of config.toml, by its name (they're all different). The database's login isn't read here
        private static string? Setting(string config, string name)
        {
            Match match = Regex.Match(config, $@"^[ \t]*{name}[ \t]*=[ \t]*(?:""([^""\r\n]*)""|([^\s#]+))", RegexOptions.Multiline);
            return match.Success ? match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value : null;
        }

        // It becomes part of a query
        private static string Table(string config, string name, string usual) =>
            Setting(config, name) is { Length: > 0 and <= 64 } table && table.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? table : usual;

        // On the game thread. The items and what the player has of them; replies from there when they're on this server, or
        // from a background task when their things have to come from the database
        public void Read(PluginDatabase database, string steamId, Action<PanelResult> reply, Action<Exception> failed, CancellationToken stop)
        {
            List<Item> items = Items();
            var id = new SteamID(ulong.Parse(steamId));
            if (StoreLink.Api() is { } api && Player(steamId) is { } player && StoreLink.Credits(api, player) is >= 0 and var credits)
            {
                bool? vipHere = IsVip(player, _vipFlag);
                reply(Page(items, id, new Mine(credits, true, vipHere, StoreLink.OwnsAll(api, player), StoreLink.Items(api, player), StoreLink.Equipped(api, player), Earn(id, vipHere))));
                return;
            }

            // Who may see what is asked here, on the game thread
            bool ownsAll = _setup.FreeFlag.Length > 0 && AdminManager.PlayerHasPermissions(id, _setup.FreeFlag);
            bool? vip = (_vipFlag.Length > 0 && AdminManager.PlayerHasPermissions(id, _vipFlag)) || IsStaff(id, _vipFlag) ? true : null;
            List<Item> seen = items.Where(i => Sees(i, id)).ToList();
            var free = seen.Where(i => i.Flag.Length > 0).Select(i => i.Id).ToHashSet();
            var earn = Earn(id, vip);
            Setup setup = _setup;
            _ = Task.Run(async () =>
            {
                try
                {
                    var parameters = new Dictionary<string, object?> { ["@steamid"] = ulong.Parse(steamId) };
                    // The three reads share one budget: the panel waits for one answer
                    var (credits, owned, equipped) = await PluginDatabase.WithinBudgetAsync(async within =>
                    {
                        async Task<List<Dictionary<string, string?>>> Rows(string table, string columns) =>
                            (await database.PageAsync($"SELECT {columns} FROM `{table}` WHERE SteamID = @steamid LIMIT @limit OFFSET @offset",
                                null, parameters, 1, 500, (_, value) => Convert.ToString(value, CultureInfo.InvariantCulture), within)).Rows;
                        // Never expires: the year 1, which not every database can turn into a time
                        return (await Rows(setup.Players, "Credits AS credits"),
                            await Rows(setup.Items, "UniqueId AS id, Price AS price, IF(DateOfExpiration > '2000-01-01', DATE_FORMAT(DateOfExpiration, '%Y-%m-%d %H:%i:%s'), '') AS until"),
                            await Rows(setup.Equipped, "UniqueId AS id"));
                    }, stop);
                    reply(Page(seen, free, new Mine(long.TryParse(credits.FirstOrDefault()?["credits"], out long has) ? has : 0, false, vip, ownsAll,
                        owned.Select(o => new StoreLink.Owned(o["id"] ?? "", int.TryParse(o["price"], out int price) ? price : 0,
                            DateTime.TryParse(o["until"], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime until) ? until : DateTime.MinValue)).ToList(),
                        equipped.Select(e => e["id"] ?? "").ToList(), earn)));
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    failed(error);
                }
            });
        }

        // On the game thread: one action by the player on one item. The store checks less than its own menu does (not flags, for
        // one), so what the menu wouldn't offer is refused here
        public PanelResult Do(string steamId, string action, string itemId)
        {
            if (StoreLink.Api() is not { } api)
                return PanelResult.Refused("The store isn't loaded on this server.");
            if (Player(steamId) is not { } player)
                return PanelResult.Refused("Join the server to use the store.");
            int credits = StoreLink.Credits(api, player);
            if (credits < 0)
                return PanelResult.Refused("The store is still loading your items. Try again in a moment.");
            if (Items().FirstOrDefault(i => i.Id == itemId) is not { } item || StoreLink.Item(api, itemId) is not { } own || !Sees(item, new SteamID(player.SteamID)))
                return PanelResult.Refused("That item isn't in the store.");

            StoreLink.Owned? owned = StoreLink.Items(api, player).FirstOrDefault(i => i.Id == itemId);
            bool free = item.Flag.Length > 0 || StoreLink.OwnsAll(api, player);
            bool on = StoreLink.Equipped(api, player).Contains(itemId);
            try
            {
                switch (action)
                {
                    case "buy":
                        if (owned != null || free)
                            return PanelResult.Refused("You already have that.");
                        if (item.Hidden)
                            return PanelResult.Refused("That item isn't in the store.");
                        if (item.VipOnly && !IsVip(player, _vipFlag))
                            return PanelResult.Refused("That item is only for VIPs.");
                        if (credits < item.Price)
                            return PanelResult.Refused("You don't have enough credits.");
                        return StoreLink.Buy(api, player, own) ? PanelResult.Done("Bought.") : PanelResult.Refused("The store refused that.");
                    case "equip":
                        if (owned == null && !free)
                            return PanelResult.Refused("You don't have that.");
                        if (on)
                            return PanelResult.Done("Equipped.");
                        if (item.Team.Length > 0 && player.TeamNum != (item.Team == "T" ? 2 : 3))
                            return PanelResult.Refused("That item is for the other team.");
                        return StoreLink.Equip(api, player, own) ? PanelResult.Done("Equipped.") : PanelResult.Refused("The store refused that.");
                    case "unequip":
                        if (on)
                            StoreLink.Unequip(api, player, own);
                        return StoreLink.Equipped(api, player).Contains(itemId) ? PanelResult.Refused("The store refused that.") : PanelResult.Done("Unequipped.");
                    case "sell":
                        if (owned == null)
                            return PanelResult.Refused("You don't have that.");
                        if (free || SellsFor(owned) is null)
                            return PanelResult.Refused("That item can't be sold.");
                        return StoreLink.Sell(api, player, own) ? PanelResult.Done("Sold.") : PanelResult.Refused("The store refused that.");
                    default:
                        return PanelResult.Refused("That action isn't offered.");
                }
            }
            catch (TargetInvocationException)
            {
                // An item its config leaves something out of ("slot")
                return PanelResult.Refused("The store refused that.");
            }
        }

        // Who may buy items marked "viponly": VIPs (by Store.VipFlag, or one of VIPCore's), and staff, who rank above them
        public static bool IsVip(CCSPlayerController player, string flag) =>
            (flag.Length > 0 && AdminManager.PlayerHasPermissions(player, flag)) || IsStaff(new SteamID(player.SteamID), flag) || VipCoreLink.IsVip(player);

        // Any of CounterStrikeSharp's admin flags besides the perks. Another plugin's own flag may be just a perk
        private static bool IsStaff(SteamID id, string vipFlag) =>
            AdminManager.GetPlayerAdminData(id)?.GetAllFlags().Any(f => f.StartsWith("@css/", StringComparison.OrdinalIgnoreCase)
                && f is not ("@css/vip" or "@css/reservation") && !f.Equals(vipFlag, StringComparison.OrdinalIgnoreCase)) == true;

        public static bool IsVipOnly(Dictionary<string, string> item) => item.TryGetValue("viponly", out string? value) && value.Equals("true", StringComparison.OrdinalIgnoreCase);

        public static CCSPlayerController? Player(string steamId) =>
            Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && !p.IsBot && p.Connected == PlayerConnectedState.Connected && p.SteamID.ToString() == steamId);

        // What selling gives, as the store's menu offers it: nothing under 2 credits
        private int? SellsFor(StoreLink.Owned owned) => _setup.Selling && (int)(owned.Price * _setup.SellRatio) is > 1 and var credits ? credits : null;

        private static bool Sees(Item item, SteamID player) => item.Gates.All(flags => Passes(player, flags));

        // The store's own check: "@css/vip,#vip,7656119...", any of them
        private static bool Passes(SteamID player, string flags) => flags.Split(',').Any(flag =>
            (flag.StartsWith('@') && AdminManager.PlayerHasPermissions(player, flag)) || (flag.StartsWith('#') && AdminManager.PlayerInGroup(player, flag)) || flag == player.SteamId64.ToString());

        private PanelResult Page(List<Item> items, SteamID id, Mine mine)
        {
            List<Item> seen = items.Where(i => Sees(i, id)).ToList();
            return Page(seen, seen.Where(i => i.Flag.Length > 0).Select(i => i.Id).ToHashSet(), mine);
        }

        // The first row is the player's, the rest are the items. free: theirs by an admin flag
        private PanelResult Page(List<Item> items, HashSet<string> free, Mine mine)
        {
            var owned = mine.Items.Where(i => i.Until == DateTime.MinValue || i.Until > DateTime.Now).GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First());
            var rows = new List<Dictionary<string, string?>>
            {
                new()
                {
                    ["credits"] = mine.Credits.ToString(CultureInfo.InvariantCulture),
                    ["here"] = mine.Here ? "yes" : "",
                    ["vip"] = mine.Vip switch { true => "yes", false => "no", _ => "" }
                }
            };
            foreach (var (key, value) in mine.Earn)
                rows[0][key] = value;
            foreach (Item item in items)
            {
                StoreLink.Owned? has = owned.GetValueOrDefault(item.Id);
                bool given = mine.OwnsAll || free.Contains(item.Id);
                if (item.Hidden && has == null && !given)
                    continue;
                rows.Add(new()
                {
                    ["id"] = item.Id,
                    ["name"] = item.Name,
                    ["category"] = item.Category,
                    ["type"] = item.Type,
                    ["price"] = item.Price.ToString(CultureInfo.InvariantCulture),
                    ["team"] = item.Team,
                    ["lasts"] = item.Lasts > 0 ? item.Lasts.ToString(CultureInfo.InvariantCulture) : "",
                    ["viponly"] = item.VipOnly ? "yes" : "",
                    ["value"] = item.Value,
                    ["image"] = item.Image,
                    ["owned"] = given ? "free" : has != null ? "yes" : "",
                    ["on"] = mine.Equipped.Contains(item.Id) && (given || has != null) ? "yes" : "",
                    ["sell"] = !given && has != null ? SellsFor(has)?.ToString(CultureInfo.InvariantCulture) ?? "" : "",
                    ["until"] = has != null && has.Until > DateTime.MinValue ? new DateTimeOffset(has.Until).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) : ""
                });
            }
            return new PanelResult
            {
                Ok = true,
                Data = new PanelDataPage { Columns = rows.SelectMany(r => r.Keys).Distinct().Select(key => new PanelDataColumn(key, key)).ToList(), Rows = rows, PageSize = rows.Count, Total = rows.Count - 1 }
            };
        }

        // The store's items in their categories, from its own file: the API gives items without them. Read again when it changes
        private List<Item> Items()
        {
            const string file = "plugins/cs2-store/cs2-store.json";
            string path = Path.Combine(PluginDatabase.CssRoot, "configs", file);
            DateTime written = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (_catalog is { } kept && kept.Written == written)
                return kept.Items;
            var items = new List<Item>();
            if (PluginDatabase.ReadConfig(file) is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("Items", out JsonElement all) && all.ValueKind == JsonValueKind.Object)
                Walk(all, "", "", new(), items);
            items = items.GroupBy(i => i.Id).Select(g => g.Last()).ToList();   // As the store: the last one with an id counts
            _catalog = (written, items);
            return items;
        }

        private static void Walk(JsonElement block, string category, string team, List<string> gates, List<Item> items)
        {
            foreach (JsonProperty entry in block.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Object)
                    continue;
                string Value(string name) => PluginDatabase.Text(entry.Value, name) ?? "";
                string name = entry.Name.Trim('*', ' '), flag = Value("flag");
                List<string> needs = flag.Length > 0 ? gates.Append(flag).ToList() : gates;
                string side = Value("team") switch { "2" or "Terrorist" => "T", "3" or "CounterTerrorist" => "CT", _ => team };
                if (side.Length == 0 && Value("type") == "playerskin")
                    side = Value("slot") switch { "2" => "T", "3" => "CT", _ => "" };   // An agent's team is its slot
                if (!entry.Value.TryGetProperty("uniqueid", out _))
                {
                    Walk(entry.Value, category.Length > 0 ? category : name, side, needs, items);
                    continue;
                }
                string type = Value("type"), id = Value("uniqueid");
                if (!Types.Contains(type) || id.Length is 0 or > 256 || (entry.Value.TryGetProperty("enable", out JsonElement on) && !on.ToString().Equals("true", StringComparison.OrdinalIgnoreCase))
                    || !int.TryParse(Value("price"), out int price) || price < 0)
                    continue;
                // For the page to show: a colour ("255 0 0", "{Red}"), a tag's text (a chat tag's colour first, "{Red}Queen"), or "random" when the store picks a new colour
                // each time. Nothing for an item with a particle or model of its own
                string value = type is "chattag" ? Value("color") + Value("value")
                    : type is "scoretag" or "chatcolor" or "namecolor" ? Value("value")
                    : type is "equipment" or "wings" or "playerskin" ? "" : Value("color") is { Length: > 0 } color ? color : Value("model").Length > 0 ? "" : "random";
                // An agent's picture, when WeaponPaints has one for its model
                string image = type == "playerskin" ? WeaponPaints.WeaponPaintsData.AgentPicture(Value("model")) : "";
                items.Add(new Item(id, name, category, type, price, side, long.TryParse(Value("expiration"), out long lasts) ? lasts : 0,
                    Yes(entry.Value, "viponly"), Yes(entry.Value, "hide"), flag, needs, value.Length <= 64 ? value : "", image.Length <= 256 ? image : ""));
            }
        }

        // "true" or true
        private static bool Yes(JsonElement item, string name) => item.TryGetProperty(name, out JsonElement value) && value.ToString().Equals("true", StringComparison.OrdinalIgnoreCase);
    }
}
