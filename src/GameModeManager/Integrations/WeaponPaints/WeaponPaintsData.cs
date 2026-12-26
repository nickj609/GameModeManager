// Included libraries
using System.Globalization;
using System.Text.Json;
using CounterStrikeSharp.API;
using Write = (string Sql, System.Collections.Generic.Dictionary<string, object?> Parameters);

// Declare namespace
namespace GameModeManager.Integrations.WeaponPaints
{
    // Define class
    // cs2-WeaponPaints for the web panel's Skins page (Panel.SkinPicker). WeaponPaints has no command that sets
    // a skin, only wp_refresh to load a player's again, so this is the one place GameModeManager writes to another plugin's
    // database: fixed upserts (wp_player_skins, _knife, _gloves, _agents, _music, _pins), for the player who is signed in to
    // the panel and nobody else. Skins come from the item files WeaponPaints itself ships, so only what it knows can be saved.
    public sealed partial class WeaponPaintsData : PluginDataSource
    {
        // Define class properties
        public override string Id => "weaponpaints";
        public override string Name => "WeaponPaints";
        public override string Folder => "WeaponPaints";
        public override string? ProbeTable => "wp_player_skins";
        public override List<PanelDataList> Lists { get; } = new();   // Nothing for staff: players read and change their own

        public const int MaxNameTag = 20;                             // As in the game
        private const int MaxList = 300;                              // Every weapon, knife and pair of gloves for both teams, and room to spare
        private const string NotOffered = "That skin isn't offered.";
        private const string DefaultKnife = "weapon_knife";
        private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(3);   // As WeaponPaints' own !wp

        private sealed record Item(string Kind, int Weapon, string Class, int Paint, string Name, string Finish, string Image, string Team = "");   // Team: "" is both
        private sealed record Options(string Language, bool Skins, bool Knives, bool Gloves, bool Agents, bool Music, bool Pins);
        private sealed record Catalog(Options Options, DateTime Written, List<Item> Items);

        private volatile Options _options = new("en", true, true, true, true, true, true);
        private volatile Catalog? _catalog;
        private readonly Dictionary<string, DateTime> _saved = new();   // Game thread only

        // Define class methods
        public override DataQuery? Query(string list, string filter, string search) => null;

        public override (PluginDatabase? Database, string? Problem) Connect()
        {
            const string file = "plugins/WeaponPaints/WeaponPaints.json";
            JsonElement? config = PluginDatabase.ReadConfig(file);
            if (config is { ValueKind: JsonValueKind.Object } root)
            {
                JsonElement additional = root.TryGetProperty("Additional", out JsonElement block) && block.ValueKind == JsonValueKind.Object ? block : default;
                bool On(string name) => additional.ValueKind != JsonValueKind.Object || !additional.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.False;
                string language = PluginDatabase.Text(root, "SkinsLanguage") ?? "en";
                // It becomes part of a file name
                if (language.Length is 0 or > 10 || !language.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
                    language = "en";
                _options = new Options(language, On("SkinEnabled"), On("KnifeEnabled"), On("GloveEnabled"), On("AgentEnabled"), On("MusicEnabled"), On("PinsEnabled"));
            }
            return PluginDatabase.FromConfig(config, Name, file);
        }

        // Off the game thread. view=loadout: every weapon, knife and glove with what the player has on it for each team.
        // view=items: one weapon's finishes. view=stickers, charms: a page of them.
        public async Task<PanelResult> ReadAsync(PluginDatabase database, string steamId, PanelCommand command, CancellationToken stop)
        {
            if (command.Arg("view") is "stickers" or "charms")
                return Pick(command);
            List<Item> items = Items();
            if (command.Arg("view") == "items")
            {
                if (!int.TryParse(command.Arg("weapon"), out int weapon) || items.Where(i => i.Weapon == weapon).ToList() is not { Count: > 0 } finishes)
                    return PanelResult.Refused("That weapon isn't offered.");
                return Page(new() { "paint", "name", "image", "team" }, finishes.Select(i => new Dictionary<string, string?>
                {
                    ["paint"] = i.Paint.ToString(),
                    ["name"] = i.Finish,
                    ["image"] = i.Image,
                    ["team"] = i.Team
                }).ToList());
            }

            var parameters = new Dictionary<string, object?> { ["@steamid"] = steamId };
            Options options = _options;
            var none = new List<Dictionary<string, string?>>();
            // The reads share one budget: the panel waits for one answer
            var (skins, knives, gloves, music, pins, agents) = await PluginDatabase.WithinBudgetAsync(async within =>
            {
                async Task<List<Dictionary<string, string?>>> Rows(string table, string columns) =>
                    (await database.PageAsync($"SELECT weapon_team AS team, {columns} FROM {table} WHERE steamid = @steamid ORDER BY weapon_team LIMIT @limit OFFSET @offset",
                        null, parameters, 1, 500, (_, value) => Text(value), within)).Rows;
                return (await Rows("wp_player_skins", "weapon_defindex AS weapon, weapon_paint_id AS paint, weapon_wear AS wear, weapon_seed AS seed, weapon_nametag AS nametag, weapon_stattrak AS stattrak, " +
                        string.Join(", ", Enumerable.Range(0, StickerSlots).Select(s => $"weapon_sticker_{s} AS sticker{s}")) + ", weapon_keychain AS charm"),
                    await Rows("wp_player_knife", "knife"),
                    await Rows("wp_player_gloves", "weapon_defindex AS weapon"),
                    options.Music ? await Rows("wp_player_music", "music_id AS id") : none,
                    options.Pins ? await Rows("wp_player_pins", "id") : none,
                    // One row for both teams, not one each as the others
                    !options.Agents ? none : (await database.PageAsync("SELECT agent_t AS t, agent_ct AS ct FROM wp_player_agents WHERE steamid = @steamid LIMIT @limit OFFSET @offset",
                        null, parameters, 1, 1, (_, value) => Text(value), within)).Rows);
            }, stop);

            // WeaponPaints reads team 0 as both teams, then lets a team's own row replace it
            static Dictionary<string, string?>? For(IEnumerable<Dictionary<string, string?>> rows, string team) =>
                rows.LastOrDefault(r => r["team"] == team) ?? rows.LastOrDefault(r => r["team"] is not ("2" or "3"));

            var result = new List<Dictionary<string, string?>>();
            foreach (var weapon in items.GroupBy(i => i.Weapon))
            {
                Item first = weapon.FirstOrDefault(i => i.Paint == 0) ?? weapon.First();
                var row = new Dictionary<string, string?>
                {
                    ["kind"] = first.Kind,
                    ["weapon"] = first.Weapon.ToString(),
                    ["name"] = first.Name,
                    ["image"] = first.Image
                };
                foreach (var (key, team) in new[] { ("t", "2"), ("ct", "3") })
                {
                    var skin = For(skins.Where(s => s["weapon"] == row["weapon"]), team);
                    Item? item = first.Kind switch
                    {
                        "agent" => weapon.FirstOrDefault(i => i.Team == key && i.Class == agents.FirstOrDefault()?[key]),
                        "music" or "pin" => weapon.FirstOrDefault(i => i.Paint.ToString() == For(first.Kind == "music" ? music : pins, team)?["id"]),
                        _ => weapon.FirstOrDefault(i => i.Paint.ToString() == skin?["paint"])
                    };
                    row[$"{key}_on"] = (first.Kind switch
                    {
                        "knife" => For(knives, team)?["knife"] == first.Class,
                        "gloves" => For(gloves, team)?["weapon"] == row["weapon"],
                        _ => item is { Paint: > 0 }
                    }) ? "true" : "false";
                    row[$"{key}_paint"] = item?.Paint.ToString() ?? "0";
                    row[$"{key}_finish"] = item?.Finish ?? "";
                    row[$"{key}_image"] = item?.Image ?? "";
                    row[$"{key}_wear"] = skin?["wear"] ?? "0.01";
                    row[$"{key}_seed"] = skin?["seed"] ?? "0";
                    row[$"{key}_nametag"] = skin?["nametag"] ?? "";
                    row[$"{key}_stickers"] = first.Kind == "weapon" ? StickersOf(skin) : "[]";
                    row[$"{key}_charm"] = first.Kind == "weapon" ? CharmOf(skin) : "";
                    row[$"{key}_stattrak"] = skin?["stattrak"] is "true" or "1" ? "true" : "false";
                }
                result.Add(row);
            }
            return Page(result.FirstOrDefault()?.Keys.ToList() ?? new(), result);
        }

        // On the game thread: whether this player may save now (one save every few seconds, as it reloads their weapons)
        public string? Wait(string steamId)
        {
            DateTime now = DateTime.UtcNow;
            if (_saved.TryGetValue(steamId, out DateTime last) && now - last < Cooldown)
                return "Wait a few seconds before the next change.";
            foreach (string old in _saved.Where(s => now - s.Value >= Cooldown).Select(s => s.Key).ToList())
                _saved.Remove(old);
            _saved[steamId] = now;
            return null;
        }

        // Off the game thread. Saves one weapon, knife or pair of gloves, or with "skins" a whole list of them (a loadout) in one
        // transaction. "replace" (a list only) first puts those teams back to the player's own look. The stickers and charm on
        // the same rows stay as they are unless "attachments" says they were sent; the StatTrak count gets the kills since the last one.
        public async Task<PanelResult> SaveAsync(PluginDatabase database, string steamId, PanelCommand command, CancellationToken stop,
            Dictionary<(int Team, int Weapon), int>? kills = null)
        {
            List<Item> items = Items();
            var writes = new List<Write>();
            List<Write> counted = KillWrites(steamId, kills ?? new());
            if (command.Arg("skins").Length == 0)
            {
                if ((Find(items, command.Arg) is { } item ? Add(writes, steamId, item, command.Arg) : NotOffered) is string problem)
                    return PanelResult.Refused(problem);
                await database.WriteAsync(counted.Concat(writes).ToList(), stop);
                return PanelResult.Done("Saved.");
            }

            List<Dictionary<string, string>>? list;
            try { list = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(command.Arg("skins")); }
            catch (JsonException) { list = null; }
            if (list == null || list.Count > MaxList || list.Any(s => s == null))
                return PanelResult.Refused("That list of skins can't be read.");
            if (command.Arg("replace") is { Length: > 0 } replace)
            {
                if (Teams(replace) is not { } cleared)
                    return PanelResult.Refused("Choose T, CT or both.");
                foreach (int team in cleared)
                    Clear(writes, steamId, team);
            }
            // A skin this server's WeaponPaints doesn't have is left out, not a reason to refuse the rest
            int skipped = 0;
            foreach (Dictionary<string, string> skin in list)
            {
                string Arg(string key) => skin.GetValueOrDefault(key) ?? "";
                if (Find(items, Arg) is not { } item)
                    skipped++;
                else if (Add(writes, steamId, item, Arg) is string problem)
                    return PanelResult.Refused(problem);
            }
            if (writes.Count == 0)
                return PanelResult.Refused(NotOffered);
            await database.WriteAsync(counted.Concat(writes).ToList(), stop);
            PanelResult done = PanelResult.Done("Saved.");
            done.Output = skipped.ToString(CultureInfo.InvariantCulture);
            return done;
        }

        private static int[]? Teams(string team) => team switch { "t" => new[] { 2 }, "ct" => new[] { 3 }, "both" => new[] { 2, 3 }, _ => null };

        // remove: back to the player's own look, so any finish will do. A knife's own "Default" finish (paint 0) is a pick like any other.
        private static Item? Find(List<Item> items, Func<string, string> arg)
        {
            bool remove = arg("remove") == "true";
            int paint = 0;
            return !int.TryParse(arg("weapon"), out int weapon) || (!remove && !int.TryParse(arg("paint"), out paint))
                ? null : items.FirstOrDefault(i => i.Weapon == weapon && (remove || i.Paint == paint));
        }

        // One skin's statements, or why it can't be saved
        private string? Add(List<Write> writes, string steamId, Item item, Func<string, string> arg)
        {
            if (Teams(arg("team")) is not { } teams)
                return "Choose T, CT or both.";
            bool remove = arg("remove") == "true", gloves = item.Kind == "gloves";
            if (item.Kind is "agent" or "music" or "pin")
            {
                if (!remove && item.Team.Length > 0 && arg("team") != item.Team)
                    return "That agent is for the other team.";
                foreach (int team in teams)
                    writes.Add(ExtraWrite(steamId, team, item.Kind, remove ? "null" : item.Class, remove ? 0 : item.Paint));
                return null;
            }
            if (!float.TryParse(arg("wear"), NumberStyles.Float, CultureInfo.InvariantCulture, out float wear) || wear is not (>= 0 and <= 1))
                return "Wear goes from 0 to 1.";
            if (!int.TryParse(arg("seed"), out int seed) || seed is < 0 or > 1000)
                return "The pattern goes from 0 to 1000.";
            string nameTag = arg("nametag").Trim();
            if (nameTag.Length > MaxNameTag || nameTag.Any(char.IsControl))
                return $"A name tag can be up to {MaxNameTag} characters.";

            var columns = new Dictionary<string, object?>
            {
                ["weapon_paint_id"] = remove ? 0 : item.Paint,
                ["weapon_wear"] = wear,
                ["weapon_seed"] = seed,
                ["weapon_nametag"] = gloves || nameTag.Length == 0 ? null : nameTag,
                ["weapon_stattrak"] = !gloves && arg("stattrak") == "true"
            };
            if (item.Kind == "weapon" && Attachments(arg, remove, columns) is string wrong)
                return wrong;

            foreach (int team in teams)
            {
                // The column names are the fixed ones above and in Attachments; only values come from the panel
                var parameters = columns.ToDictionary(c => "@" + c.Key, c => c.Value);
                parameters["@steamid"] = steamId;
                parameters["@team"] = team;
                parameters["@weapon"] = item.Weapon;
                writes.Add(($"INSERT INTO wp_player_skins (steamid, weapon_team, weapon_defindex, {string.Join(", ", columns.Keys)}) " +
                    $"VALUES (@steamid, @team, @weapon, {string.Join(", ", columns.Keys.Select(c => "@" + c))}) " +
                    $"ON DUPLICATE KEY UPDATE {string.Join(", ", columns.Keys.Select(c => $"{c} = @{c}"))}", parameters));
                // Which knife or gloves the player has is in its own table; removing it puts their own back
                if (item.Kind == "knife")
                    writes.Add(Knife(steamId, team, remove ? DefaultKnife : item.Class));
                else if (gloves)
                    writes.Add(Gloves(steamId, team, remove ? 0 : item.Weapon));
            }
            return null;
        }

        // One team back to the player's own look. A team's own row wins over a "both teams" one (team 0), so those are
        // covered by a plain row for this team rather than changed, as the other team may still use them.
        private void Clear(List<Write> writes, string steamId, int team)
        {
            writes.Add(("INSERT INTO wp_player_skins (steamid, weapon_team, weapon_defindex, weapon_paint_id, weapon_wear, weapon_seed, weapon_nametag, weapon_stattrak) " +
                "SELECT DISTINCT @steamid, @team, had.weapon_defindex, 0, 0.01, 0, NULL, 0 FROM wp_player_skins AS had WHERE had.steamid = @steamid AND had.weapon_team IN (0, @team) " +
                "ON DUPLICATE KEY UPDATE wp_player_skins.weapon_paint_id = 0, wp_player_skins.weapon_wear = 0.01, wp_player_skins.weapon_seed = 0, " +
                "wp_player_skins.weapon_nametag = NULL, wp_player_skins.weapon_stattrak = 0, " +
                string.Join(", ", Enumerable.Range(0, StickerSlots).Select(s => $"wp_player_skins.weapon_sticker_{s} = '0;0;0;0;0;0;0'")) + ", wp_player_skins.weapon_keychain = '0;0;0;0;0'",
                new() { ["@steamid"] = steamId, ["@team"] = team }));
            writes.Add(Knife(steamId, team, DefaultKnife));
            writes.Add(Gloves(steamId, team, 0));
            ClearExtras(writes, steamId, team);
        }

        private static Write Knife(string steamId, int team, string knife) =>
            ("INSERT INTO wp_player_knife (steamid, weapon_team, knife) VALUES (@steamid, @team, @knife) ON DUPLICATE KEY UPDATE knife = @knife",
                new() { ["@steamid"] = steamId, ["@team"] = team, ["@knife"] = knife });

        private static Write Gloves(string steamId, int team, int weapon) =>
            ("INSERT INTO wp_player_gloves (steamid, weapon_team, weapon_defindex) VALUES (@steamid, @team, @weapon) ON DUPLICATE KEY UPDATE weapon_defindex = @weapon",
                new() { ["@steamid"] = steamId, ["@team"] = team, ["@weapon"] = weapon });

        // On the game thread, after a save: WeaponPaints reads the player's skins again, if they're on this server
        public static void Refresh(string steamId)
        {
            if (Utilities.GetPlayers().Any(p => p.IsValid && !p.IsBot && p.SteamID.ToString() == steamId))
                Server.ExecuteCommand($"wp_refresh {steamId}");
        }

        // WeaponPaints' own item files (plugins/WeaponPaints/data), read again when it's updated or its config changes
        private List<Item> Items()
        {
            Options options = _options;
            string folder = DataFolder();
            string skins = Path.Combine(folder, $"skins_{options.Language}.json"), gloves = Path.Combine(folder, $"gloves_{options.Language}.json");
            DateTime written = File.GetLastWriteTimeUtc(skins);
            if (_catalog is { } kept && kept.Options == options && kept.Written == written)
                return kept.Items;

            var items = Read(skins, false).Where(i => i.Kind == "knife" ? options.Knives : options.Skins).ToList();
            if (options.Gloves && File.Exists(gloves))
                items.AddRange(Read(gloves, true).Where(i => i.Weapon > 0));
            items.AddRange(ExtraItems(options));
            _catalog = new Catalog(options, written, items);
            return items;
        }

        private static List<Item> Read(string path, bool gloves)
        {
            var items = new List<Item>();
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonElement entry in document.RootElement.EnumerateArray())
            {
                // "paint" is a number or a string in these files; "paint_name" is "AK-47 | Redline" or "★ Karambit | Doppler"
                if (!int.TryParse(PluginDatabase.Text(entry, "weapon_defindex"), out int weapon) || !int.TryParse(PluginDatabase.Text(entry, "paint"), out int paint))
                    continue;
                string weaponClass = PluginDatabase.Text(entry, "weapon_name") ?? "", full = (PluginDatabase.Text(entry, "paint_name") ?? "").Replace("★", "").Trim();
                int split = full.IndexOf('|');
                string kind = gloves ? "gloves" : weaponClass.StartsWith("weapon_knife", StringComparison.Ordinal) || weaponClass == "weapon_bayonet" ? "knife" : "weapon";
                if (weaponClass == DefaultKnife)
                    continue;
                items.Add(new Item(kind, weapon, weaponClass, paint, split < 0 ? full : full[..split].Trim(), split < 0 ? "Default" : full[(split + 1)..].Trim(),
                    PluginDatabase.Text(entry, "image") ?? ""));
            }
            return items;
        }

        private static string? Text(object? value) => value switch
        {
            null => null,
            bool on => on ? "true" : "false",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()
        };

        private static PanelResult Page(List<string> keys, List<Dictionary<string, string?>> rows) => new()
        {
            Ok = true,
            Data = new PanelDataPage { Columns = keys.Select(k => new PanelDataColumn(k, k)).ToList(), Rows = rows, PageSize = rows.Count, Total = rows.Count }
        };
    }
}
