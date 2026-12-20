// Included libraries
using System.Globalization;
using System.Text.Json;
using Write = (string Sql, System.Collections.Generic.Dictionary<string, object?> Parameters);

// Declare namespace
namespace GameModeManager.Integrations.WeaponPaints
{
    // Define class
    // What goes with the skins: stickers and a charm on a weapon (columns of its wp_player_skins row), and one agent, music kit
    // and pin for each team (their own tables). Only what WeaponPaints' own item files have can be saved.
    public sealed partial class WeaponPaintsData
    {
        // Define class properties
        public const int StickerSlots = 5;
        private const int AgentId = -1, MusicId = -2, PinId = -3;     // Not weapons: their place in the panel's list
        private const int PictureRows = 60;                           // A page of stickers or charms to pick from

        private sealed record Extra(int Id, string Name, string Image);
        private sealed record ExtraList(string Path, DateTime Written, List<Extra> Items, Dictionary<int, Extra> ById);

        private volatile ExtraList? _stickers, _charms;

        // Define class methods
        private static string DataFile(string name, string language)
        {
            string path = Path.Combine(DataFolder(), $"{name}_{language}.json");
            return File.Exists(path) ? path : Path.Combine(DataFolder(), $"{name}_en.json");
        }

        private static string DataFolder()
        {
            string folder = Path.Combine(PluginDatabase.CssRoot, "plugins", "WeaponPaints", "data");
            return Directory.Exists(folder) ? folder : Path.Combine(PluginDatabase.CssRoot, "plugins", "disabled", "WeaponPaints", "data");   // Loaded from there
        }

        private ExtraList Stickers() => _stickers = Read(_stickers, "stickers");
        private ExtraList Charms() => _charms = Read(_charms, "keychains");

        // Kept until the file is replaced: there are about 12,000 stickers
        private ExtraList Read(ExtraList? kept, string name)
        {
            string path = DataFile(name, _options.Language);
            DateTime written = File.GetLastWriteTimeUtc(path);
            if (kept != null && kept.Path == path && kept.Written == written)
                return kept;
            var items = new List<Extra>();
            if (File.Exists(path))
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
                foreach (JsonElement entry in document.RootElement.EnumerateArray())
                    if (int.TryParse(PluginDatabase.Text(entry, "id"), out int id) && id > 0)
                        items.Add(new Extra(id, AfterBar(PluginDatabase.Text(entry, "name") ?? ""), PluginDatabase.Text(entry, "image") ?? ""));
            }
            return new ExtraList(path, written, items, items.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First()));
        }

        // "Sticker | Shooter (Foil)" is Shooter (Foil)
        private static string AfterBar(string name) => name.IndexOf('|') is >= 0 and int at ? name[(at + 1)..].Trim() : name.Trim();

        // Agents, music kits and pins as items like the skins are, so they're listed and picked the same way
        private static IEnumerable<Item> ExtraItems(Options options)
        {
            if (options.Agents)
            {
                string path = DataFile("agents", options.Language);
                foreach (JsonElement entry in Entries(path))
                {
                    // An agent has no number of its own here, only its picture's: agent-4613.png
                    string image = PluginDatabase.Text(entry, "image") ?? "", model = PluginDatabase.Text(entry, "model") ?? "";
                    int dash = image.LastIndexOf('-'), dot = image.LastIndexOf('.');
                    if (model.Length is 0 or > 64 || dash < 0 || dot < dash || !int.TryParse(image[(dash + 1)..dot], out int id))
                        continue;
                    yield return new Item("agent", AgentId, model, id, "Agent", (PluginDatabase.Text(entry, "agent_name") ?? "").Trim(), image,
                        PluginDatabase.Text(entry, "team") == "3" ? "ct" : "t");
                }
            }
            foreach (var (on, kind, weapon, name, file) in new[] { (options.Music, "music", MusicId, "Music kit", "music"), (options.Pins, "pin", PinId, "Pin", "collectibles") })
                if (on)
                    foreach (JsonElement entry in Entries(DataFile(file, options.Language)))
                        if (int.TryParse(PluginDatabase.Text(entry, "id"), out int id) && id is > 0 and <= ushort.MaxValue)
                            yield return new Item(kind, weapon, "", id, name, AfterBar(PluginDatabase.Text(entry, "name") ?? ""), PluginDatabase.Text(entry, "image") ?? "");
        }

        // Each agent's picture by its model, as cs2-store names one ("agents/models/ctm_diver/ctm_diver_variantb.vmdl"), for the
        // store's agent skins: from WeaponPaints' own list ("ctm_diver/ctm_diver_variantb"), kept until the file is replaced
        private static (string Path, DateTime Written, Dictionary<string, string> Pictures)? _agentPictures;

        public static string AgentPicture(string model)
        {
            string path = DataFile("agents", "en");
            DateTime written = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (_agentPictures is not { } kept || kept.Path != path || kept.Written != written)
            {
                var pictures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsonElement entry in Entries(path))
                    if (PluginDatabase.Text(entry, "model") is { Length: > 0 } name && PluginDatabase.Text(entry, "image") is { Length: > 0 } image)
                        pictures.TryAdd(name, image);
                _agentPictures = kept = (path, written, pictures);
            }
            string key = model.Replace('\\', '/');
            key = key.StartsWith("agents/models/", StringComparison.OrdinalIgnoreCase) ? key["agents/models/".Length..] : key;
            key = key.EndsWith(".vmdl", StringComparison.OrdinalIgnoreCase) ? key[..^".vmdl".Length] : key;
            return kept.Pictures.GetValueOrDefault(key) ?? "";
        }

        private static List<JsonElement> Entries(string path)
        {
            if (!File.Exists(path))
                return new();
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
        }

        // view=stickers and view=charms: a page of them, found by name
        private PanelResult Pick(PanelCommand command)
        {
            List<Extra> all = (command.Arg("view") == "stickers" ? Stickers() : Charms()).Items;
            string[] words = command.Arg("search").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(8).ToArray();
            List<Extra> found = words.Length == 0 ? all : all.Where(i => words.All(w => i.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
            int page = int.TryParse(command.Arg("page"), out int asked) ? Math.Clamp(asked, 1, Math.Max(1, (found.Count + PictureRows - 1) / PictureRows)) : 1;
            PanelResult result = Page(new() { "id", "name", "image" }, found.Skip((page - 1) * PictureRows).Take(PictureRows).Select(i => new Dictionary<string, string?>
            {
                ["id"] = i.Id.ToString(),
                ["name"] = i.Name,
                ["image"] = i.Image
            }).ToList());
            result.Data!.Page = page;
            result.Data.PageSize = PictureRows;
            result.Data.Total = found.Count;
            return result;
        }

        // A row's stickers for the panel: one entry a slot, null when it's empty. "value" is what's saved again: id;x;y;wear;scale;rotation
        private string StickersOf(Dictionary<string, string?>? row)
        {
            if (row == null)
                return "[]";
            ExtraList stickers = Stickers();
            return JsonSerializer.Serialize(Enumerable.Range(0, StickerSlots).Select(slot =>
                row.GetValueOrDefault($"sticker{slot}")?.Split(';') is { Length: 7 } p && int.TryParse(p[0], out int id) && stickers.ById.TryGetValue(id, out Extra? sticker)
                    ? new { value = string.Join(';', p[0], p[2], p[3], p[4], p[5], p[6]), name = sticker.Name, image = sticker.Image } : null));
        }

        // id;x;y;z;seed, as it's stored
        private string CharmOf(Dictionary<string, string?>? row) =>
            row?.GetValueOrDefault("charm") is { } value && value.Split(';') is { Length: 5 } p && int.TryParse(p[0], out int id) && Charms().ById.TryGetValue(id, out Extra? charm)
                ? JsonSerializer.Serialize(new { value, name = charm.Name, image = charm.Image }) : "";

        // The sticker and charm columns to save with a weapon, or why not. Nothing when the panel sent neither: they stay as they are
        private string? Attachments(Func<string, string> arg, bool remove, Dictionary<string, object?> columns)
        {
            if (arg("attachments") != "true" && !remove)
                return null;
            string[] slots = remove ? Array.Empty<string>() : arg("stickers").Split('|');
            for (int slot = 0; slot < StickerSlots; slot++)
            {
                string value = slots.ElementAtOrDefault(slot) ?? "";
                if (value.Length == 0)
                {
                    columns[$"weapon_sticker_{slot}"] = "0;0;0;0;0;0;0";
                    continue;
                }
                string[] parts = value.Split(';');
                if (parts.Length != 6 || !int.TryParse(parts[0], out int id) || !Stickers().ById.ContainsKey(id))
                    return "That sticker isn't offered.";
                if (Numbers(parts[1..], (-1, 1), (-1, 1), (0, 1), (0.1f, 3), (-360, 360)) is not { } n)
                    return "That sticker's size or position isn't a number.";
                columns[$"weapon_sticker_{slot}"] = $"{id};0;{n[0]};{n[1]};{n[2]};{n[3]};{n[4]}";
            }
            string charm = remove ? "" : arg("charm");
            if (charm.Length == 0)
            {
                columns["weapon_keychain"] = "0;0;0;0;0";
                return null;
            }
            string[] c = charm.Split(';');
            if (c.Length != 5 || !int.TryParse(c[0], out int charmId) || !Charms().ById.ContainsKey(charmId))
                return "That charm isn't offered.";
            if (Numbers(c[1..4], (-20, 20), (-20, 20), (-20, 20)) is not { } at || !int.TryParse(c[4], out int seed) || seed is < 0 or > 100000)
                return "That charm's position or pattern isn't a number.";
            columns["weapon_keychain"] = $"{charmId};{at[0]};{at[1]};{at[2]};{seed}";
            return null;
        }

        // Each number kept within its limits, written the way WeaponPaints reads them; null when one isn't a number
        private static string[]? Numbers(string[] texts, params (float Min, float Max)[] limits)
        {
            var numbers = new string[limits.Length];
            for (int i = 0; i < limits.Length; i++)
            {
                if (!float.TryParse(texts.ElementAtOrDefault(i), NumberStyles.Float, CultureInfo.InvariantCulture, out float number) || float.IsNaN(number))
                    return null;
                numbers[i] = Math.Clamp(number, limits[i].Min, limits[i].Max).ToString("0.####", CultureInfo.InvariantCulture);
            }
            return numbers;
        }

        // An agent ("null" is the team's own), music kit or pin (0 is none) for one team
        private static Write ExtraWrite(string steamId, int team, string kind, string model, int id) => kind switch
        {
            "agent" when team == 3 => ("INSERT INTO wp_player_agents (steamid, agent_ct) VALUES (@steamid, @model) ON DUPLICATE KEY UPDATE agent_ct = @model",
                new() { ["@steamid"] = steamId, ["@model"] = model }),
            "agent" => ("INSERT INTO wp_player_agents (steamid, agent_t) VALUES (@steamid, @model) ON DUPLICATE KEY UPDATE agent_t = @model",
                new() { ["@steamid"] = steamId, ["@model"] = model }),
            "music" => ("INSERT INTO wp_player_music (steamid, weapon_team, music_id) VALUES (@steamid, @team, @id) ON DUPLICATE KEY UPDATE music_id = @id",
                new() { ["@steamid"] = steamId, ["@team"] = team, ["@id"] = id }),
            _ => ("INSERT INTO wp_player_pins (steamid, weapon_team, id) VALUES (@steamid, @team, @id) ON DUPLICATE KEY UPDATE id = @id",
                new() { ["@steamid"] = steamId, ["@team"] = team, ["@id"] = id })
        };

        private void ClearExtras(List<Write> writes, string steamId, int team)
        {
            Options options = _options;
            foreach (var (on, kind) in new[] { (options.Agents, "agent"), (options.Music, "music"), (options.Pins, "pin") })
                if (on)
                    writes.Add(ExtraWrite(steamId, team, kind, "null", 0));
        }
    }
}
