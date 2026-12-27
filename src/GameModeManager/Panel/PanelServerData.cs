// Included libraries
using System.Globalization;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Panel
{
    // Define class
    // The "server" data source: this server's own live lists, read on the game thread with no database. Players (with
    // Kick and Message), and CounterStrikeSharp's admins and groups: admins.json, admin_groups.json and whatever CS2-SimpleAdmin loaded
    // into AdminManager, the same list css_admins_list prints. Admins and groups are read only here: they change in their
    // files or through CS2-SimpleAdmin's commands (its own lists).
    public static class PanelServerData
    {
        public const string Id = "server";
        private const string SimpleAdmin = "CS2-SimpleAdmin";
        private const int MaxMessage = 160;

        public static PanelDataSource Describe() => new()
        {
            Id = Id,
            Name = "This server",
            Available = true,
            Lists = new()
            {
                new PanelDataList
                {
                    Id = "players", Label = "Players", Search = true, Flag = "@css/generic",
                    Actions = PlayerActions()
                },
                new PanelDataList { Id = "admins", Label = "Server admins", Search = true, Flag = "@css/generic" },
                new PanelDataList { Id = "groups", Label = "Admin groups", Flag = "@css/generic" }
            }
        };

        // Message is CS2-SimpleAdmin's css_psay, so it's offered only while that's loaded
        private static List<PanelDataAction> PlayerActions()
        {
            var actions = new List<PanelDataAction> { new() { Id = "kick", Label = "Kick", Row = true, Flag = "@css/kick", Fields = new() { "steamid" } } };
            if (PanelPlugins.Loaded(SimpleAdmin))
                actions.Add(new() { Id = "message", Label = "Message", Row = true, Flag = "@css/chat", Fields = new() { "steamid", "text" } });
            return actions;
        }

        public static string TeamName(byte team) => team switch { 2 => "T", 3 => "CT", 1 => "Spectator", _ => "" };

        // On the game thread
        public static PanelResult Query(PanelCommand command)
        {
            string search = command.Arg("search").Trim();
            int page = int.TryParse(command.Arg("page"), out int number) && number is >= 1 and <= 10000 ? number : 1;
            var (columns, rows) = command.Arg("list") switch
            {
                "players" => Players(),
                "admins" => Admins(),
                "groups" => Groups(),
                _ => (new List<PanelDataColumn>(), (List<Dictionary<string, string?>>?)null)
            };
            if (rows == null)
                return PanelResult.Refused("That list isn't offered.");
            if (search.Length > 0)
                rows = rows.Where(r => (r.GetValueOrDefault("name") ?? "").Contains(search, StringComparison.OrdinalIgnoreCase) || r.GetValueOrDefault("steamid") == search).ToList();
            const int pageSize = 25;
            return new PanelResult
            {
                Ok = true,
                Data = new PanelDataPage { Columns = columns, Rows = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), Page = page, PageSize = pageSize, Total = rows.Count }
            };
        }

        // On the game thread: Kick, as the engine's kickid takes it, and Message, both by SteamID
        public static PanelResult Moderate(PanelCommand command, ILogger logger)
        {
            bool message = command.Arg("action") == "message";
            if (command.Arg("list") != "players" || (!message && command.Arg("action") != "kick"))
                return PanelResult.Refused("That action isn't offered for this list.");
            string steamId = command.Arg("steamid");
            if (!PanelData.IsSteamId(steamId))
                return PanelResult.Refused("Enter a SteamID64 (17 digits, starting 7656119).");
            string text = command.Arg("text").Trim();
            if (message && !PanelPlugins.Loaded(SimpleAdmin))
                return PanelResult.Refused("Messages need CS2-SimpleAdmin, which isn't loaded on this server.");
            if (message && !PanelData.CleanText(text, MaxMessage, false))
                return PanelResult.Refused($"Write a message without quotes, semicolons, backslashes or line breaks ({MaxMessage} characters at most).");
            CCSPlayerController? player = Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && !p.IsBot && p.AuthorizedSteamID?.SteamId64.ToString() == steamId);
            if (player == null)
                return PanelResult.Refused("That player isn't on the server any more.");
            if (player.UserId is not int userId)
                return PanelResult.Refused($"That player can't be {(message ? "messaged" : "kicked")} right now.");
            string name = PanelProtocol.Plain(player.PlayerName, 128);
            if (message)
            {
                logger.LogInformation("[Panel] {Admin} ({SteamId}) messaged {Player} ({Target}): {Text}", command.AdminName, command.AdminSteamId, name, steamId, text);
                // Not in quotes: css_psay shows everything after the player as it was typed
                Server.ExecuteCommand($"css_psay #{userId} {text}");
                return PanelResult.Done($"Message sent to {name}.");
            }
            logger.LogInformation("[Panel] {Admin} ({SteamId}) kicked {Player} ({Target})", command.AdminName, command.AdminSteamId, name, steamId);
            Server.ExecuteCommand($"kickid {userId} \"Kicked by an admin\"");
            return PanelResult.Done($"Kicked {name}.");
        }

        private static (List<PanelDataColumn>, List<Dictionary<string, string?>>?) Players()
        {
            var columns = new List<PanelDataColumn>
            {
                new("name", "Player"), new("steamid", "SteamID", "steamid"), new("team", "Team"),
                new("score", "Score", "number"), new("kills", "K", "number"), new("deaths", "D", "number"), new("ping", "Ping", "number")
            };
            var rows = Utilities.GetPlayers()
                .Where(p => p.IsValid && !p.IsBot && !p.IsHLTV && p.AuthorizedSteamID != null)
                .OrderBy(p => p.TeamNum).ThenByDescending(p => p.Score)
                .Select(p => new Dictionary<string, string?>
                {
                    ["name"] = PanelProtocol.Plain(p.PlayerName, 128),
                    ["steamid"] = p.AuthorizedSteamID!.SteamId64.ToString(),
                    ["team"] = TeamName(p.TeamNum),
                    ["score"] = p.Score.ToString(CultureInfo.InvariantCulture),
                    ["kills"] = (p.ActionTrackingServices?.MatchStats.Kills ?? 0).ToString(CultureInfo.InvariantCulture),
                    ["deaths"] = (p.ActionTrackingServices?.MatchStats.Deaths ?? 0).ToString(CultureInfo.InvariantCulture),
                    ["ping"] = p.Ping.ToString()
                }).ToList();
            return (columns, rows);
        }

        // AdminManager keeps its lists private; css_admins_list prints them. Read the same dictionaries (CssInternals). When a
        // CounterStrikeSharp update changed them, the admins who are online come from its public API instead.
        private static (List<PanelDataColumn>, List<Dictionary<string, string?>>?) Admins()
        {
            var columns = new List<PanelDataColumn> { new("name", "Admin"), new("steamid", "SteamID", "steamid"), new("groups", "Groups"), new("flags", "Flags"), new("immunity", "Immunity", "number") };
            var rows = new List<Dictionary<string, string?>>();
            if (CssInternals.Admins() is { } admins)
            {
                foreach (System.Collections.DictionaryEntry entry in admins)
                {
                    if (entry.Key is not SteamID id || entry.Value is not AdminData data)
                        continue;
                    string steamId = id.SteamId64.ToString();
                    rows.Add(new()
                    {
                        // admins.json names an admin by its key, which AdminData doesn't keep: the panel fills in names it has seen
                        ["name"] = PanelProtocol.Plain(Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && p.AuthorizedSteamID?.SteamId64 == id.SteamId64)?.PlayerName, 128),
                        ["steamid"] = steamId,
                        ["groups"] = string.Join(' ', data.Groups.OrderBy(g => g)),
                        ["flags"] = string.Join(' ', data.GetAllFlags().OrderBy(f => f)),
                        ["immunity"] = data.Immunity.ToString()
                    });
                }
            }
            else
            {
                foreach (CCSPlayerController player in Utilities.GetPlayers().Where(p => p.IsValid && !p.IsBot && p.AuthorizedSteamID != null))
                {
                    if (AdminManager.GetPlayerAdminData(player) is not { } data)
                        continue;
                    rows.Add(new()
                    {
                        ["name"] = PanelProtocol.Plain(player.PlayerName, 128),
                        ["steamid"] = player.AuthorizedSteamID!.SteamId64.ToString(),
                        ["groups"] = string.Join(' ', data.Groups.OrderBy(g => g)),
                        ["flags"] = string.Join(' ', data.GetAllFlags().OrderBy(f => f)),
                        ["immunity"] = data.Immunity.ToString()
                    });
                }
            }
            return (columns, rows.OrderByDescending(r => int.TryParse(r["immunity"], out int i) ? i : 0).ThenBy(r => r["steamid"]).ToList());
        }

        private static (List<PanelDataColumn>, List<Dictionary<string, string?>>?) Groups()
        {
            var columns = new List<PanelDataColumn> { new("group", "Group"), new("immunity", "Immunity", "number"), new("flags", "Flags") };
            var rows = new List<Dictionary<string, string?>>();
            if (CssInternals.Groups() is { } groups)
            {
                foreach (System.Collections.DictionaryEntry entry in groups)
                {
                    if (entry.Value is not AdminGroupData data)
                        continue;
                    rows.Add(new()
                    {
                        ["group"] = entry.Key?.ToString(),
                        ["immunity"] = data.Immunity.ToString(),
                        ["flags"] = string.Join(' ', data.Flags.OrderBy(f => f))
                    });
                }
            }
            return (columns, rows.OrderByDescending(r => int.TryParse(r["immunity"], out int i) ? i : 0).ToList());
        }
    }
}
