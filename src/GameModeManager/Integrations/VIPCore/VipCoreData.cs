// Included libraries
using System.Text.Json;

// Declare namespace
namespace GameModeManager.Integrations.VIPCore
{
    // Define class
    // VIPCore's players for the web panel's VIPs page. Reads are SELECTs on its vip_users table, with the connection in its own
    // config; writes are its console commands (css_vip_adduser, css_vip_updateuser, css_vip_deleteuser), which work for
    // players who aren't on the server. Servers with the same ServerId and database share their VIPs.
    public sealed class VipCoreData : PluginDataSource
    {
        // Define class properties
        public override string Id => "vipcore";
        public override string Name => "VIPCore";
        public override string Folder => "VIPCore";

        private static PanelDataAction Act(string id, string label, bool row, params string[] fields) => new() { Id = id, Label = label, Row = row, Flag = "@css/root", Fields = fields.ToList() };

        private readonly PanelDataList _vips = new()
        {
            // @css/root, as VIPCore's own commands
            Id = "vips", Label = "VIPs", Search = true, Flag = "@css/root",
            Actions = new()
            {
                Act("addvip", "Add VIP", false, "steamid", "group", "minutes"),
                Act("setgroup", "Group", true, "steamid", "group"),
                Act("settime", "Length", true, "steamid", "minutes"),
                Act("removevip", "Remove", true, "steamid")
            }
        };

        public override List<PanelDataList> Lists => new() { _vips };

        // From its config: which VIPs are this server's, and the unit its commands take a length in
        private long _serverId;
        private int _timeMode;

        // Define class methods
        public override (PluginDatabase? Database, string? Problem) Connect()
        {
            const string file = "plugins/VIPCore/vip_core.json";
            var config = PluginDatabase.ReadConfig(file);
            if (config is { ValueKind: JsonValueKind.Object } root)
            {
                _serverId = long.TryParse(PluginDatabase.Text(root, "ServerId"), out long id) ? id : 0;
                _timeMode = int.TryParse(PluginDatabase.Text(root, "TimeMode"), out int mode) ? mode : 0;
            }
            // Its groups, for the panel's choices. A name that couldn't go into a console line safely isn't offered
            _vips.Groups = PluginDatabase.ReadConfig("plugins/VIPCore/vip.json") is { ValueKind: JsonValueKind.Object } groups
                ? groups.EnumerateObject().Select(g => g.Name).Where(g => PanelData.CleanText(g, 32, false) && g is not ("-" or "-s")).ToList() : new();
            return PluginDatabase.FromConfig(config, Name, file);
        }

        public override DataQuery? Query(string list, string filter, string search)
        {
            if (list != _vips.Id)
                return null;
            var parameters = new Dictionary<string, object?> { ["@sid"] = _serverId, ["@now"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            string where = "sid = @sid AND (expires = 0 OR expires > @now)";
            if (search.Length > 0)
            {
                var (like, steamId) = PluginDatabase.Search(search);
                where += " AND (name LIKE @like OR account_id = @account)";
                parameters["@like"] = like;
                parameters["@account"] = PanelData.IsSteamId(steamId) ? long.Parse(steamId) - PluginDatabase.SteamId64Base : -1;
            }
            // Added while they were off the server: VIPCore keeps them as "unknown", with the time they were added as a visit,
            // until they join. The ".at" values are the moments themselves, so the panel can say "in 5 days"
            return new DataQuery(
                new() { new("name", "Player"), new("steamid", "SteamID", "steamid"), new("group", "Group"), new("ends", "Ends", "time"), new("visit", "Last visit", "time") },
                "SELECT IF(name = 'unknown', '', name) AS name, account_id AS steamid, `group`, expires AS ends, expires AS `ends.at`, " +
                "IF(name = 'unknown', 0, lastvisit) AS visit, IF(name = 'unknown', 0, lastvisit) AS `visit.at` " +
                $"FROM vip_users WHERE {where} ORDER BY expires = 0, expires, account_id LIMIT @limit OFFSET @offset",
                $"SELECT COUNT(*) FROM vip_users WHERE {where}",
                parameters,
                (column, value) => column switch
                {
                    "steamid" => (Convert.ToInt64(value) + PluginDatabase.SteamId64Base).ToString(),
                    "ends" or "visit" => PluginDatabase.Time(value),
                    "ends.at" or "visit.at" => Convert.ToInt64(value) > 0 ? value!.ToString() : null,
                    _ => value?.ToString()
                });
        }

        // VIPCore says this only in the server's console, so it's checked here for the panel to show
        public override string? Refusal(string list, string action, PanelCommand command) =>
            action is "addvip" or "setgroup" && !_vips.Groups.Contains(command.Arg("group")) ? "VIPCore has no group with that name." : null;

        public override string? Command(string list, string action, PanelCommand command)
        {
            string steamId = command.Arg("steamid");
            return action switch
            {
                "addvip" => $"css_vip_adduser {steamId} \"{command.Arg("group")}\" {Time(command)}",
                "setgroup" => $"css_vip_updateuser {steamId} \"{command.Arg("group")}\" -s",
                "settime" => $"css_vip_updateuser {steamId} -s {Time(command)}",
                "removevip" => $"css_vip_deleteuser {steamId}",
                _ => null
            };
        }

        // The panel's minutes in VIPCore's unit (TimeMode), rounded up, as 0 would make it permanent
        private long Time(PanelCommand command)
        {
            long minutes = long.Parse(command.Arg("minutes"));
            return _timeMode switch
            {
                1 => minutes,
                2 => (minutes + 59) / 60,
                3 => (minutes + 1439) / 1440,
                _ => minutes * 60
            };
        }
    }
}
