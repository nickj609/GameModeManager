// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

// Declare namespace
namespace GameModeManager.Integrations.SimpleAdmin
{
    // Define class
    // CS2-SimpleAdmin's bans, mutes and warnings for the web panel's Moderation page. The connection comes from SimpleAdmin's
    // API (simpleadmin:api, GetConnectionString) when it has one, else from its own config. Reads are SELECTs on its tables
    // (sa_bans, sa_mutes, sa_warns; the same database for all its servers); writes are its console commands (css_addban,
    // css_unban, css_addmute ...), which update its cache and its own logs.
    public sealed partial class SimpleAdminData : PluginDataSource
    {
        // Define class properties
        public override string Id => "simpleadmin";
        public override string Name => "CS2-SimpleAdmin";
        public override string Folder => "CS2-SimpleAdmin";

        private static PanelDataAction Top(string id, string label, string flag) => new() { Id = id, Label = label, Flag = flag, Fields = new() { "steamid", "minutes", "reason" } };
        private static PanelDataAction Row(string id, string label, string flag, Dictionary<string, string> when) => new() { Id = id, Label = label, Flag = flag, Row = true, Fields = new() { "steamid" }, When = when };

        // Its own lists, then the linked accounts while SimpleAdmin checks for them (SimpleAdminData.Alts.cs)
        public override List<PanelDataList> Lists => _alts ? Own.Concat(AltLists).ToList() : Own;

        private static readonly List<PanelDataList> Own = new()
        {
            new PanelDataList
            {
                Id = "bans", Label = "Bans", Search = true, Flag = "@css/ban", Filters = new() { "active", "all" },
                Actions = new() { Top("ban", "Ban", "@css/ban"), Row("unban", "Unban", "@css/unban", new() { ["status"] = "ACTIVE" }) }
            },
            new PanelDataList
            {
                Id = "mutes", Label = "Mutes & gags", Search = true, Flag = "@css/chat", Filters = new() { "active", "all" },
                Actions = new()
                {
                    Top("mute", "Mute", "@css/chat"), Top("gag", "Gag", "@css/chat"), Top("silence", "Silence", "@css/chat"),
                    Row("unmute", "Unmute", "@css/chat", new() { ["status"] = "ACTIVE", ["type"] = "MUTE" }),
                    Row("ungag", "Ungag", "@css/chat", new() { ["status"] = "ACTIVE", ["type"] = "GAG" }),
                    Row("unsilence", "Lift mute and gag", "@css/chat", new() { ["status"] = "ACTIVE", ["type"] = "SILENCE" })
                }
            },
            // Warnings: css_warn takes a player on the server (#userid), so Warn works only while they're on this one
            new PanelDataList
            {
                Id = "warns", Label = "Warnings", Search = true, Flag = "@css/kick", Filters = new() { "active", "all" },
                Actions = new() { new PanelDataAction { Id = "warn", Label = "Warn", Flag = "@css/kick", Fields = new() { "steamid", "reason" } } }
            },
            // Admins and groups: @css/root, as SimpleAdmin's own commands, through css_addadmin / css_deladmin / css_addgroup (SimpleAdmin reloads its admins)
            new PanelDataList
            {
                Id = "admins", Label = "Admins", Search = true,
                Actions = new()
                {
                    new PanelDataAction { Id = "addadmin", Label = "Add admin", Flag = "@css/root", Fields = new() { "steamid", "name", "flags", "immunity", "minutes" } },
                    new PanelDataAction { Id = "removeadmin", Label = "Remove", Row = true, Flag = "@css/root", Fields = new() { "steamid" } }
                }
            },
            new PanelDataList
            {
                Id = "groups", Label = "Groups",
                Actions = new()
                {
                    new PanelDataAction { Id = "addgroup", Label = "Add group", Flag = "@css/root", Fields = new() { "group", "flags", "immunity" } },
                    new PanelDataAction { Id = "removegroup", Label = "Remove", Row = true, Flag = "@css/root", Fields = new() { "group" } }
                }
            }
        };

        // Each list's table and its extra column
        private static readonly Dictionary<string, (string Table, bool Type)> Tables = new()
        {
            ["bans"] = ("sa_bans", false),
            ["mutes"] = ("sa_mutes", true),
            ["warns"] = ("sa_warns", false)
        };

        // This server as sa_servers names it: what a ban's origin is matched with
        public override string? ServerKey => SimpleAdminLink.ServerAddress();

        // SimpleAdmin writes and compares its times in its config's Timezone ("UTC" unless the owner changed it)
        private TimeZoneInfo _zone = TimeZoneInfo.Utc;

        // Define class methods
        // The config's Timezone, or UTC for one the server doesn't know, as SimpleAdmin does
        internal static TimeZoneInfo Zone(System.Text.Json.JsonElement? config)
        {
            try
            {
                return config is { ValueKind: System.Text.Json.JsonValueKind.Object } settings && PluginDatabase.Text(settings, "Timezone") is { Length: > 0 } zone
                    ? TimeZoneInfo.FindSystemTimeZoneById(zone) : TimeZoneInfo.Utc;
            }
            catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return TimeZoneInfo.Utc;
            }
        }

        private string Time(object? value) => PluginDatabase.Time(value is DateTime time ? PluginDatabase.ToUtc(time, _zone) : value);

        public override (PluginDatabase? Database, string? Problem) Connect()
        {
            const string file = "plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.json";
            var config = PluginDatabase.ReadConfig(file);
            var (fromConfig, problem) = PluginDatabase.FromConfig(config, Name, file);
            _zone = Zone(config);
            // Its own multi-account check (on by default): the panel's linked accounts follow it
            _alts = !(config is { ValueKind: System.Text.Json.JsonValueKind.Object } settings && settings.TryGetProperty("CheckMultiAccountsByIp", out var check) && check.ValueKind == System.Text.Json.JsonValueKind.False);
            // A SQLite setup is refused by FromConfig; otherwise the API's connection string is the one SimpleAdmin really uses
            if (problem != null && problem.Contains("MySQL and MariaDB only"))
                return (null, problem);
            return PluginDatabase.FromConnectionString(SimpleAdminLink.ConnectionString()) is { } fromApi ? (fromApi, null) : (fromConfig, problem);
        }

        public override DataQuery? Query(string list, string filter, string search)
        {
            if (list is "linked" or "evaders")
                return _alts ? AltQuery(list, search) : null;
            if (list is "admins" or "groups")
                return AdminQuery(list, search);
            if (!Tables.TryGetValue(list, out var table))
                return null;
            var parameters = new Dictionary<string, object?>();
            // Active: also not past its end, as SimpleAdmin marks a finished one a little later (the panel shows it as Expired)
            string where = filter == "all" ? "1=1" : "status = 'ACTIVE' AND (duration = 0 OR DATE_ADD(created, INTERVAL duration MINUTE) > @now)";
            if (filter != "all")
                parameters["@now"] = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zone);
            if (search.Length > 0)
            {
                var (like, steamId) = PluginDatabase.Search(search);
                where += " AND (player_name LIKE @like OR player_steamid = @steamid)";
                parameters["@like"] = like;
                parameters["@steamid"] = steamId;
            }
            string type = table.Type ? ", type" : "";
            // Bans keep the player's IP: it's turned into their country here (the IP never leaves the server), so a banned
            // player who hasn't joined since the panel was set up still gets their flag
            string country = list == "bans" ? ", player_ip AS country" : "";
            // And the server that issued each ban, as sa_servers names it ("ip:port", never its RCON password): the panel sends
            // an appeal to that server's staff (ServerKey)
            string origin = list == "bans" ? $", (SELECT s.address FROM sa_servers s WHERE s.id = {table.Table}.server_id) AS origin" : "";
            var columns = new List<PanelDataColumn> { new("name", "Player"), new("steamid", "SteamID", "steamid") };
            if (table.Type)
                columns.Add(new("type", "Type"));
            columns.AddRange(new PanelDataColumn[] { new("reason", "Reason"), new("admin", "Admin"), new("created", "Issued", "time"), new("length", "Length"), new("status", "Status", "status") });

            return new DataQuery(columns,
                $"SELECT player_name AS name, player_steamid AS steamid{type}{country}{origin}, reason, admin_name AS admin, created, duration AS length, status FROM {table.Table} WHERE {where} ORDER BY id DESC LIMIT @limit OFFSET @offset",
                $"SELECT COUNT(*) FROM {table.Table} WHERE {where}",
                parameters,
                (column, value) => column switch
                {
                    "created" => Time(value),
                    "length" => PluginDatabase.Minutes(value),
                    "country" => Panel.PanelCountries.Shared?.OfAddress(value?.ToString()),
                    _ => value?.ToString()
                });
        }

        // sa_admins with its flags (sa_admins_flags) and group (sa_groups); sa_groups with its flags and how many admins use it
        private DataQuery AdminQuery(string list, string search)
        {
            var parameters = new Dictionary<string, object?>();
            if (list == "groups")
                return new DataQuery(
                    new() { new("group", "Group"), new("immunity", "Immunity", "number"), new("flags", "Flags"), new("members", "Admins", "number") },
                    "SELECT g.name AS `group`, g.immunity, (SELECT GROUP_CONCAT(f.flag ORDER BY f.flag SEPARATOR ' ') FROM sa_groups_flags f WHERE f.group_id = g.id) AS flags, " +
                    "(SELECT COUNT(*) FROM sa_admins a WHERE a.group_id = g.id) AS members FROM sa_groups g ORDER BY g.immunity DESC, g.name LIMIT @limit OFFSET @offset",
                    "SELECT COUNT(*) FROM sa_groups",
                    parameters,
                    (column, value) => value?.ToString());

            string where = "1=1";
            if (search.Length > 0)
            {
                var (like, steamId) = PluginDatabase.Search(search);
                where = "(a.player_name LIKE @like OR a.player_steamid = @steamid)";
                parameters["@like"] = like;
                parameters["@steamid"] = steamId;
            }
            return new DataQuery(
                new() { new("name", "Admin"), new("steamid", "SteamID", "steamid"), new("group", "Group"), new("flags", "Flags"), new("immunity", "Immunity", "number"), new("ends", "Ends", "time") },
                "SELECT a.player_name AS name, a.player_steamid AS steamid, COALESCE(g.name, '') AS `group`, " +
                "(SELECT GROUP_CONCAT(f.flag ORDER BY f.flag SEPARATOR ' ') FROM sa_admins_flags f WHERE f.admin_id = a.id) AS flags, a.immunity, a.ends " +
                $"FROM sa_admins a LEFT JOIN sa_groups g ON g.id = a.group_id WHERE {where} ORDER BY a.immunity DESC, a.player_name LIMIT @limit OFFSET @offset",
                $"SELECT COUNT(*) FROM sa_admins a WHERE {where}",
                parameters,
                (column, value) => column == "ends" ? (value == null ? "Never" : Time(value)) : value?.ToString());
        }

        public override string? Refusal(string list, string action, PanelCommand command) =>
            list == "warns" && action == "warn" && Online(command.Arg("steamid")) == null ? "They need to be on this server to be warned." : null;

        // A player on this server by SteamID64, or null
        private static CCSPlayerController? Online(string steamId) =>
            ulong.TryParse(steamId, out ulong id) ? Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && !p.IsBot && p.SteamID == id) : null;

        // css_warn takes the time before the reason (0: it never runs out): without one, the reason would be read as the time
        public static string WarnLine(int userId, string reason) => $"css_warn #{userId} 0{(reason.Length > 0 ? $" \"{reason}\"" : "")}";

        // SimpleAdmin splits flags on commas only: "@css/ban @css/kick" would be saved as one flag that gives nothing
        public static string FlagList(string flags) =>
            string.Join(",", flags.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal));

        public override string? Command(string list, string action, PanelCommand command)
        {
            if (list == "warns" && action == "warn")
            {
                string why = command.Arg("reason").Trim();
                return Online(command.Arg("steamid")) is { UserId: int userId } ? WarnLine(userId, why) : null;
            }
            if (list == "admins" && action == "addadmin")
                return $"css_addadmin {command.Arg("steamid")} \"{command.Arg("name").Trim()}\" \"{FlagList(command.Arg("flags"))}\" {command.Arg("immunity")} {command.Arg("minutes")}";
            if (list == "admins" && action == "removeadmin")
                return $"css_deladmin {command.Arg("steamid")}";
            if (list == "groups" && action == "addgroup")
            {
                string group = command.Arg("group").Trim();
                return $"css_addgroup \"{(group.StartsWith('#') ? group : "#" + group)}\" \"{FlagList(command.Arg("flags"))}\" {command.Arg("immunity")}";
            }
            if (list == "groups" && action == "removegroup")
            {
                string group = command.Arg("group").Trim();
                return $"css_delgroup \"{(group.StartsWith('#') ? group : "#" + group)}\"";
            }

            string steamId = command.Arg("steamid");
            string reason = command.Arg("reason").Trim();
            string timed(string name) => $"{name} {steamId} {command.Arg("minutes")}{(reason.Length > 0 ? $" \"{reason}\"" : "")}";
            return (list, action) switch
            {
                ("bans", "ban") => timed("css_addban"),
                ("bans", "unban") => $"css_unban {steamId}",
                ("mutes", "mute") => timed("css_addmute"),
                ("mutes", "gag") => timed("css_addgag"),
                ("mutes", "silence") => timed("css_addsilence"),
                ("mutes", "unmute") => $"css_unmute {steamId}",
                ("mutes", "ungag") => $"css_ungag {steamId}",
                ("mutes", "unsilence") => $"css_unsilence {steamId}",
                _ => null
            };
        }
    }
}
