// Included libraries
using System.Globalization;
using System.Text.Json;

// Declare namespace
namespace GameModeManager.Integrations.K4System
{
    // Define class
    // K4-System's stats and achievements for the web panel: a stats board (most kills first), a player's own numbers, every
    // achievement there is with how many have it, and one player's achievements with their progress. Read only, as the rest:
    // k4stats (while K4's stats module is on), k4times (playtime) and k4achievements (achievements module, with its
    // achievements.jsonc). Numbers are sent plain (1234, not 1,234), so the panel can work out K/D and HS% from them.
    public sealed partial class K4SystemData
    {
        // Define class properties
        private static readonly PanelDataList StatsList = new() { Id = "stats", Label = "Stats", Search = true };
        private static readonly PanelDataList StatBoard = new() { Id = "statboard", Label = "Stats", Search = true };
        // The same players best K/D first, or best headshot share, once they have the kills the panel asks for ("min"), so a
        // player with 3 kills and no deaths doesn't top them
        private static readonly PanelDataList KdBoard = new() { Id = "kdboard", Label = "K/D", Search = true };
        private static readonly PanelDataList HsBoard = new() { Id = "hsboard", Label = "HS%", Search = true };
        private const int Sample = 100;   // Kills, when the panel sends no "min"
        private static readonly PanelDataList AchievementList = new() { Id = "achievements", Label = "Achievements", Search = true, Filters = Languages };
        private static readonly PanelDataList AchievementPool = new() { Id = "allachievements", Label = "All achievements", Filters = Languages };

        // An entry of achievements.jsonc, in the file's order; Name is the file's own, else K4's translations name it
        private sealed record Achievement(string Id, string Type, int Goal, int Points, string? Name);

        // What each achievement type counts, as K4's AchievementRules.StatOf: a k4stats column
        private static readonly Dictionary<string, string> StatOf = new()
        {
            ["Kills"] = "kills", ["Headshots"] = "headshots", ["Assists"] = "assists", ["Mvps"] = "mvp", ["RoundWins"] = "round_win",
            ["MatchWins"] = "game_win", ["OpeningKills"] = "firstblood", ["BombPlants"] = "bomb_planted", ["BombDefuses"] = "bomb_defused",
            ["HostageRescues"] = "hostage_rescued", ["NoscopeKills"] = "noscope_kill", ["WallbangKills"] = "penetrated_kill",
            ["SmokeKills"] = "thrusmoke_kill", ["BlindKills"] = "flashed_kill", ["RevengeKills"] = "revenge_kill"
        };

        // A player's numbers, as the panel shows them (K/D, HS%, win rate and the rest are worked out there)
        private static readonly string[] StatColumns =
            { "kills", "deaths", "assists", "headshots", "mvp", "firstblood", "round_win", "round_lose", "game_win", "game_lose", "rounds_overall", "shoots", "hits_given" };

        // Define class methods
        // The kills the K/D and HS% boards need: the panel's "min", digits only, from 1 to 100,000; else 100
        public static int Minimum(string min) =>
            int.TryParse(min, NumberStyles.None, CultureInfo.InvariantCulture, out int kills) && kills is >= 1 and <= 100000 ? kills : Sample;

        // Null for a list that isn't one of these (the caller tries the others)
        private DataQuery? StatsQuery(Setup setup, string list, string filter, string search, int min)
        {
            var parameters = new Dictionary<string, object?>();
            string stats = $"`{setup.Prefix}k4stats`", times = $"`{setup.Prefix}k4times`", unlocked = $"`{setup.Prefix}k4achievements`";

            // K/D (kills over deaths, a death-free player's over 1) or headshots over kills, best first, of everyone with min
            // kills or more; ties by kills. The rate is worked out in the database (an exact decimal), so the places and the
            // order agree with it. The columns are the kills board's: the panel works the rates out again to show them
            if (list is "kdboard" or "hsboard" && setup.Stats)
            {
                string Rate(string table) => list == KdBoard.Id ? $"{table}kills / GREATEST({table}deaths, 1)" : $"{table}headshots / {table}kills";
                string where = "s.kills >= @min";
                parameters["@min"] = min;
                if (search.Length > 0)
                {
                    var (like, steamId) = PluginDatabase.Search(search);
                    where += " AND (s.name LIKE @like OR s.steam_id = @steamid)";
                    parameters["@like"] = like;
                    parameters["@steamid"] = steamId;
                }
                return new DataQuery(
                    new() { new("place", "#", "number"), new("name", "Player"), new("steamid", "SteamID", "steamid"), new("kills", "Kills", "number"), new("deaths", "Deaths", "number"),
                        new("assists", "Assists", "number"), new("headshots", "Headshots", "number"), new("mvp", "MVPs", "number"), new("lastseen", "Last seen", "time") },
                    $"SELECT {Place}, p.name, p.steamid, p.kills, p.deaths, p.assists, p.headshots, p.mvp, p.lastseen " +
                    $"FROM {Page($"SELECT s.name, s.steam_id AS steamid, s.kills, s.deaths, s.assists, s.headshots, s.mvp, {PluginDatabase.Stamp("s.lastseen")} AS lastseen, {Rate("s.")} AS rate FROM {stats} s WHERE {where} ORDER BY rate DESC, s.kills DESC, s.steam_id")} " +
                    $"LEFT JOIN {Above($"SELECT {Rate("")} AS score FROM {stats} WHERE kills >= @min")} ON a.score > p.rate " +
                    "GROUP BY p.steamid, p.name, p.kills, p.deaths, p.assists, p.headshots, p.mvp, p.lastseen, p.rate ORDER BY p.rate DESC, p.kills DESC, p.steamid",
                    $"SELECT COUNT(*) FROM {stats} s WHERE {where}",
                    parameters,
                    (column, value) => column switch { "lastseen" => PluginDatabase.Time(value), "name" or "steamid" => value?.ToString(), _ => Plain(value) });
            }

            // The board: everyone with a kill, most first
            if (list == StatBoard.Id && setup.Stats)
            {
                string where = "s.kills > 0";
                if (search.Length > 0)
                {
                    var (like, steamId) = PluginDatabase.Search(search);
                    where += " AND (s.name LIKE @like OR s.steam_id = @steamid)";
                    parameters["@like"] = like;
                    parameters["@steamid"] = steamId;
                }
                return new DataQuery(
                    new() { new("place", "#", "number"), new("name", "Player"), new("steamid", "SteamID", "steamid"), new("kills", "Kills", "number"), new("deaths", "Deaths", "number"),
                        new("assists", "Assists", "number"), new("headshots", "Headshots", "number"), new("mvp", "MVPs", "number"), new("lastseen", "Last seen", "time") },
                    $"SELECT {Place}, p.name, p.steamid, p.kills, p.deaths, p.assists, p.headshots, p.mvp, p.lastseen " +
                    $"FROM {Page($"SELECT s.name, s.steam_id AS steamid, s.kills, s.deaths, s.assists, s.headshots, s.mvp, {PluginDatabase.Stamp("s.lastseen")} AS lastseen FROM {stats} s WHERE {where} ORDER BY s.kills DESC, s.steam_id")} " +
                    $"LEFT JOIN {Above($"SELECT kills AS score FROM {stats} WHERE kills > 0")} ON a.score > p.kills " +
                    "GROUP BY p.steamid, p.name, p.kills, p.deaths, p.assists, p.headshots, p.mvp, p.lastseen ORDER BY p.kills DESC, p.steamid",
                    $"SELECT COUNT(*) FROM {stats} s WHERE {where}",
                    parameters,
                    (column, value) => column switch { "lastseen" => PluginDatabase.Time(value), "name" or "steamid" => value?.ToString(), _ => Plain(value) });
            }

            // Every achievement, in the file's order, with how many players have it
            if (list == AchievementPool.Id && setup.Achievements is { Count: > 0 } every)
            {
                Dictionary<string, string> words = Words(filter.Length == 0 ? "en" : filter), english = Words("en");
                string rows = Rows(every, parameters, i => $"(SELECT COUNT(*) FROM {unlocked} a WHERE a.achievement_id = @a{i}) AS players");
                return new DataQuery(
                    new() { new("name", "Achievement"), new("goal", "Goal"), new("target", "Target", "number"), new("points", "Points", "number"), new("players", "Players", "number") },
                    $"SELECT id AS name, id AS goal, id AS target, id AS points, players, id AS icon FROM {rows} ORDER BY n LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(*) FROM {rows}",
                    parameters,
                    (column, value) => column == "players" ? Plain(value) : Describe(every, column, value, words, english));
            }

            // The rest are one player's, by their exact SteamID64
            if (list is not ("stats" or "achievements") || !PanelData.IsSteamId(search))
                return null;
            parameters["@steamid"] = search;

            if (list == StatsList.Id && setup.Stats)
            {
                // Their play time too, while K4 counts it (seconds)
                string played = setup.Playtime ? $"(SELECT t.`all` FROM {times} t WHERE t.steam_id = s.steam_id)" : "NULL";
                return new DataQuery(
                    new List<PanelDataColumn> { new("steamid", "SteamID", "steamid") }.Concat(StatColumns.Select(c => new PanelDataColumn(c, c, "number")))
                        .Append(new("played", "Played", "number")).ToList(),
                    $"SELECT s.steam_id AS steamid, {string.Join(", ", StatColumns.Select(c => "s.`" + c + "`"))}, {played} AS played FROM {stats} s WHERE s.steam_id = @steamid LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(*) FROM {stats} s WHERE s.steam_id = @steamid",
                    parameters,
                    (column, value) => column == "steamid" ? value?.ToString() : Plain(value));
            }

            // Every achievement with this player's progress and when they unlocked it (empty while locked). Progress reads the
            // counter K4 reads; null when that module is off, as K4 then never unlocks it
            if (list == AchievementList.Id && setup.Achievements is { Count: > 0 } all)
            {
                Dictionary<string, string> words = Words(filter.Length == 0 ? "en" : filter), english = Words("en");
                string Progress(Achievement a) => a.Type switch
                {
                    "PlaytimeHours" => setup.Playtime ? $"(SELECT FLOOR(t.`all` / 3600) FROM {times} t WHERE t.steam_id = @steamid)" : "NULL",
                    "MissionStreak" => setup.Missions != null ? $"(SELECT ms.streak FROM `{setup.Prefix}k4missionstate` ms WHERE ms.steam_id = @steamid)" : "NULL",
                    var type => setup.Stats && StatOf.TryGetValue(type, out string? column) ? $"(SELECT s.`{column}` FROM {stats} s WHERE s.steam_id = @steamid)" : "NULL"
                };
                string rows = Rows(all, parameters, i => $"{Progress(all[i])} AS progress, (SELECT {PluginDatabase.Stamp("a.unlocked_at")} FROM {unlocked} a WHERE a.steam_id = @steamid AND a.achievement_id = @a{i}) AS unlocked");
                return new DataQuery(
                    new() { new("steamid", "SteamID", "steamid"), new("name", "Achievement"), new("goal", "Goal"), new("progress", "Progress", "number"), new("target", "Target", "number"),
                        new("points", "Points", "number"), new("unlocked", "Unlocked", "time") },
                    $"SELECT @steamid AS steamid, id AS name, id AS goal, progress, id AS target, id AS points, unlocked, id AS icon FROM {rows} ORDER BY n LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(*) FROM {rows}",
                    parameters,
                    (column, value) => column switch
                    {
                        "steamid" => value?.ToString(),
                        "progress" => Plain(value),
                        "unlocked" => value == null ? "" : PluginDatabase.Time(value),
                        _ => Describe(all, column, value, words, english)
                    });
            }
            return null;
        }

        // The achievements as rows: their order and id as parameters (as the mission pool's), plus each one's own columns
        private static string Rows(List<Achievement> achievements, Dictionary<string, object?> parameters, Func<int, string> more)
        {
            for (int i = 0; i < achievements.Count; i++)
            {
                parameters[$"@n{i}"] = i;
                parameters[$"@a{i}"] = achievements[i].Id;
            }
            return $"({string.Join(" UNION ALL ", achievements.Select((_, i) => $"SELECT @n{i} AS n, @a{i} AS id, {more(i)}"))}) p";
        }

        // An achievement's own columns, from its id
        private static string? Describe(List<Achievement> achievements, string column, object? value, Dictionary<string, string> words, Dictionary<string, string> english)
        {
            if (achievements.FirstOrDefault(a => a.Id == value?.ToString()) is not { } achievement)
                return null;
            return column switch
            {
                "name" => achievement.Name ?? words.GetValueOrDefault($"achievement.name.{achievement.Id}") ?? english.GetValueOrDefault($"achievement.name.{achievement.Id}") ?? achievement.Id,
                "goal" => Goal(achievement, words, english),
                "target" => achievement.Goal.ToString(CultureInfo.InvariantCulture),
                "points" => achievement.Points.ToString(CultureInfo.InvariantCulture),
                "icon" => Icon(achievement.Type, null),
                _ => null
            };
        }

        // "Get 100 kills", in K4's own words: its mission line for a stat, its own for play time and the mission streak
        private static string Goal(Achievement achievement, Dictionary<string, string> words, Dictionary<string, string> english)
        {
            string key = achievement.Type switch
            {
                "PlaytimeHours" => "achievement.goal.playtime-hours",
                "MissionStreak" => "achievement.goal.mission-streak",
                var type => "mission." + Capital().Replace(type, "-$0").TrimStart('-').ToLowerInvariant()
            };
            string? text = words.GetValueOrDefault(key) ?? english.GetValueOrDefault(key);
            try
            {
                return text == null ? $"{achievement.Type}: {achievement.Goal}" : string.Format(CultureInfo.InvariantCulture, ChatColour().Replace(text, ""), achievement.Goal, "").Trim();
            }
            catch (FormatException)
            {
                return $"{achievement.Type}: {achievement.Goal}";
            }
        }

        // achievements.jsonc, in its order: K4 writes its default list there on first load
        private static List<Achievement>? ReadAchievements()
        {
            if (PluginFile("achievements.jsonc") is not { } file)
                return null;
            var achievements = new List<Achievement>();
            foreach (JsonProperty entry in file.EnumerateObject())
                if (entry.Value.ValueKind == JsonValueKind.Object && PluginDatabase.Text(entry.Value, "Type") is { Length: > 0 } type
                    && int.TryParse(PluginDatabase.Text(entry.Value, "Goal"), out int goal) && goal > 0 && entry.Name.Trim().Length is > 0 and <= 64)
                    achievements.Add(new Achievement(entry.Name.Trim(), type.Trim(), goal,
                        int.TryParse(PluginDatabase.Text(entry.Value, "Points"), out int points) ? points : 0,
                        PluginDatabase.Text(entry.Value, "Name") is { Length: > 0 } name ? name.Trim() : null));
            return achievements;
        }

        // A count as digits only, for the panel's own sums
        private static string? Plain(object? value) => value == null ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    }
}
