// Declare namespace
namespace GameModeManager.Integrations.SimpleAdmin
{
    // Define class
    // Linked accounts for the web panel, from the IPs CS2-SimpleAdmin keeps for its own multi-account check (sa_players_ips:
    // SteamID, name, IP as a number, last used). Two lists, both @css/ban as banning: one player's linked accounts (who else
    // used one of their IPs, and whether that account is banned), and possible ban evasion (accounts with no ban that used a
    // banned account's IP, or a banned IP, after the ban, in the last 30 days). The IPs are compared here and never sent:
    // the panel only learns which accounts share one and how many. Offered while SimpleAdmin's CheckMultiAccountsByIp is on.
    public sealed partial class SimpleAdminData
    {
        // Define class properties
        private static readonly List<PanelDataList> AltLists = new()
        {
            new PanelDataList { Id = "linked", Label = "Linked accounts", Search = true, Flag = "@css/ban" },
            new PanelDataList { Id = "evaders", Label = "Possible alts", Search = true, Flag = "@css/ban" }
        };
        private const int EvasionDays = 30;
        private volatile bool _alts = true;

        // Define class methods
        private DataQuery? AltQuery(string list, string search)
        {
            var parameters = new Dictionary<string, object?>();
            // A SteamID is BIGINT in sa_players_ips and text in sa_bans: compared as numbers, so the IPs' key is used
            const string banned = "EXISTS (SELECT 1 FROM sa_bans b WHERE b.status = 'ACTIVE' AND CAST(b.player_steamid AS UNSIGNED) = o.steamid)";

            // One player's: everyone else who used one of their IPs, banned ones first
            if (list == "linked")
            {
                if (!Panel.PanelData.IsSteamId(search))
                    return null;
                parameters["@steamid"] = ulong.Parse(search);
                const string from = "FROM sa_players_ips me JOIN sa_players_ips o ON o.address = me.address AND o.steamid <> me.steamid WHERE me.steamid = @steamid";
                return new DataQuery(
                    new() { new("name", "Player"), new("steamid", "SteamID", "steamid"), new("shared", "Shared IPs", "number"), new("lastseen", "Last seen", "time"), new("status", "Status", "status") },
                    $"SELECT CAST(o.steamid AS CHAR) AS steamid, MAX(o.name) AS name, COUNT(*) AS shared, {PluginDatabase.Stamp("MAX(o.used_at)")} AS lastseen, " +
                    $"CASE WHEN {banned} THEN 'BANNED' ELSE '' END AS status {from} GROUP BY o.steamid ORDER BY status DESC, lastseen DESC LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(DISTINCT o.steamid) {from}",
                    parameters,
                    (column, value) => column == "lastseen" ? PluginDatabase.Time(value) : value?.ToString());
            }

            // Everyone with no ban who used a banned IP since its ban: each active ban's account's IPs, and an IP ban's own IP
            // The database stamps used_at in its own time zone, and SimpleAdmin writes created in its config's: created is moved by
            // what is between the two clocks before they're compared
            parameters["@now"] = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zone);
            string bans = "(SELECT i.steamid AS sid, b.player_name AS bname, b.created, i.address FROM sa_bans b JOIN sa_players_ips i ON i.steamid = CAST(b.player_steamid AS UNSIGNED) WHERE b.status = 'ACTIVE' " +
                "UNION ALL SELECT NULL, b.player_name, b.created, INET_ATON(b.player_ip) FROM sa_bans b WHERE b.status = 'ACTIVE' AND INET_ATON(b.player_ip) IS NOT NULL) x";
            string where = $"NOT {banned}";
            if (search.Length > 0)
            {
                var (like, steamId) = PluginDatabase.Search(search);
                where += " AND (o.name LIKE @like OR CAST(o.steamid AS CHAR) = @steamid)";
                parameters["@like"] = like;
                parameters["@steamid"] = steamId;
            }
            string matches = $"FROM (SELECT steamid, name, address, used_at FROM sa_players_ips WHERE used_at >= NOW() - INTERVAL {EvasionDays} DAY) o " +
                $"JOIN {bans} ON x.address = o.address AND (x.sid IS NULL OR x.sid <> o.steamid) AND o.used_at >= x.created + INTERVAL TIMESTAMPDIFF(SECOND, @now, NOW()) SECOND WHERE {where} GROUP BY o.steamid";
            return new DataQuery(
                new() { new("name", "Player"), new("steamid", "SteamID", "steamid"), new("banned", "Banned account"), new("shared", "Shared IPs", "number"), new("lastseen", "Last seen", "time") },
                $"SELECT CAST(o.steamid AS CHAR) AS steamid, MAX(o.name) AS name, MIN(x.bname) AS banned, COUNT(DISTINCT o.address) AS shared, {PluginDatabase.Stamp("MAX(o.used_at)")} AS lastseen " +
                $"{matches} ORDER BY lastseen DESC LIMIT @limit OFFSET @offset",
                $"SELECT COUNT(*) FROM (SELECT o.steamid {matches}) c",
                parameters,
                (column, value) => column == "lastseen" ? PluginDatabase.Time(value) : value?.ToString());
        }
    }
}
