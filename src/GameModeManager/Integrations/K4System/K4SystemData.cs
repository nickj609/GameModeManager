// Included libraries
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

// Declare namespace
namespace GameModeManager.Integrations.K4System
{
    // Define class
    // K4-System's ranks, missions, stats and achievements for the web panel: the Ranks board on Stats, and a player's own rank,
    // points, missions, stats and achievements. Read only: SELECTs on its k4ranks, k4missions, k4missionstate, k4stats, k4times
    // and k4achievements tables, with the connection in its own config. The rank names, mission and achievement lists come from
    // its own files, and their words from its own translations. K4 keeps one set per database and table prefix, so servers
    // that share those share them. Stats and achievements are in K4SystemData.Stats.cs.
    public sealed partial class K4SystemData : PluginDataSource
    {
        // Define class properties
        public override string Id => "k4system";
        public override string Name => "K4-System";
        public override string Folder => "K4-System";
        public override List<PanelDataList> Lists
        {
            get
            {
                Setup setup = _setup;
                var lists = new List<PanelDataList> { RankList, PlayerList };
                if (setup.Missions != null)
                    lists.AddRange(new[] { MissionList, CompletedList, TopList, PoolList });
                if (setup.Stats)
                    lists.AddRange(new[] { StatsList, StatBoard, KdBoard, HsBoard });
                if (setup.Achievements != null)
                    lists.AddRange(new[] { AchievementList, AchievementPool });
                return lists;
            }
        }
        public override string? ProbeTable => $"`{_setup.Prefix}k4ranks`";
        public override string Identity(string database) => _setup.Prefix.Length == 0 ? database : $"{database}-{_setup.Prefix}";

        private static readonly PanelDataList RankList = new() { Id = "ranks", Label = "Ranks", Search = true };
        private static readonly PanelDataList PlayerList = new() { Id = "player", Label = "Rank", Search = true };
        // Its filter is the language the missions are worded in (the panel's codes)
        private static readonly List<string> Languages = new() { "en", "de", "es", "fr", "hu", "lv", "nl", "pl", "pt-BR", "ru", "tr", "uk", "zh-Hans" };
        private static readonly PanelDataList MissionList = new() { Id = "missions", Label = "Missions", Search = true, Filters = Languages };
        private static readonly PanelDataList CompletedList = new() { Id = "completed", Label = "Completed missions", Search = true, Filters = Languages };
        private static readonly PanelDataList TopList = new() { Id = "top", Label = "Missions", Search = true };
        // Every mission K4 can hand out (missions.jsonc), for the panel's Missions page: nobody's own
        private static readonly PanelDataList PoolList = new() { Id = "pool", Label = "All missions", Filters = Languages };
        private const int KeptDays = 14;   // K4 deletes missions older than this

        private static readonly string[] Difficulties = { "easy", "medium", "hard", "weekly" };   // By the slot K4 stores
        internal const int WeeklySlot = 3;

        private sealed record Rank(string Name, long Points, int Number, bool Open);
        private sealed record Mission(string Type, int Target, string Detail, int Reward, string Icon, string Difficulty);
        // Stats and Playtime: K4's stats and playtime modules are on (their tables exist). Achievements: null while that module is off
        private sealed record Setup(string Prefix, List<Rank> Ranks, Dictionary<string, Mission>? Missions, TimeZoneInfo Zone,
            bool Stats = false, bool Playtime = false, List<Achievement>? Achievements = null);

        // Replaced whole on the game thread; a query keeps the one it started with
        private volatile Setup _setup = new("", new(), null, TimeZoneInfo.Utc);
        private readonly Dictionary<string, (DateTime Written, Dictionary<string, string> Words)> _words = new();   // Game thread only
        private volatile MissionCreditSettings? _credits;   // The store credits a finished mission also gives (Store.MissionCredits)

        // Define class methods
        // GameModeManager's config, with every load
        public void Use(MissionCreditSettings credits) => _credits = credits;

        public override (PluginDatabase? Database, string? Problem) Connect()
        {
            const string file = "plugins/K4-System/k4-system.jsonc";
            if (PluginDatabase.ReadConfig(file) is not { ValueKind: JsonValueKind.Object } root || Block(root, "storage") is not { } storage)
                return (null, $"{Name}'s config ({file}) wasn't found or isn't valid JSON.");
            if (!"mysql".Equals(PluginDatabase.Text(storage, "type"), StringComparison.OrdinalIgnoreCase))
                return (null, $"{Name} keeps its data in SQLite. The panel needs \"type\": \"mysql\" under storage in k4-system.jsonc.");
            // It becomes part of the table names
            string prefix = PluginDatabase.Text(storage, "table-prefix") ?? "";
            if (prefix.Length > 32 || !prefix.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
                return (null, $"{Name}'s table-prefix can only have letters, digits and _.");
            JsonElement? modules = Block(root, "modules");
            if (Off(modules, "ranks"))
                return (null, $"Ranks are off in {Name}'s config.");

            JsonElement? missions = Block(root, "missions");
            _setup = new Setup(prefix, ReadRanks(Block(root, "ranks")), Off(modules, "missions") ? null : ReadMissions(missions),
                Zone(missions is { } block ? PluginDatabase.Text(block, "timezone") : null),
                !Off(modules, "stats"), !Off(modules, "playtime"), Off(modules, "achievements") ? null : ReadAchievements());
            return PluginDatabase.FromConfig(storage, Name, file);
        }

        public override DataQuery? Query(string list, string filter, string search) => Query(list, filter, search, Sample);

        // The K/D and HS% boards take "min", the kills a player needs before they're ranked (the panel's Site settings)
        public override DataQuery? Query(string list, string filter, string search, PanelCommand command) => Query(list, filter, search, Minimum(command.Arg("min")));

        private DataQuery? Query(string list, string filter, string search, int min)
        {
            Setup setup = _setup;
            string ranks = $"`{setup.Prefix}k4ranks`";
            var parameters = new Dictionary<string, object?>();

            // The board: everyone with points, best first
            if (list == RankList.Id)
            {
                string where = "r.points > 0";
                if (search.Length > 0)
                {
                    var (like, steamId) = PluginDatabase.Search(search);
                    where += " AND (r.name LIKE @like OR r.steam_id = @steamid)";
                    parameters["@like"] = like;
                    parameters["@steamid"] = steamId;
                }
                return new DataQuery(
                    new() { new("place", "#", "number"), new("name", "Player"), new("steamid", "SteamID", "steamid"), new("rank", "Rank"), new("points", "Points", "number"), new("lastseen", "Last seen", "time") },
                    $"SELECT {Place}, p.name, p.steamid, p.`rank`, p.points, p.lastseen, p.`rank` AS `rank.no` " +
                    $"FROM {Page($"SELECT r.name, r.steam_id AS steamid, r.`rank`, r.points, {PluginDatabase.Stamp("r.lastseen")} AS lastseen FROM {ranks} r WHERE {where} ORDER BY r.points DESC, r.steam_id")} " +
                    $"LEFT JOIN {Above($"SELECT points AS score FROM {ranks} WHERE points > 0")} ON a.score > p.points " +
                    "GROUP BY p.steamid, p.name, p.`rank`, p.points, p.lastseen ORDER BY p.points DESC, p.steamid",
                    $"SELECT COUNT(*) FROM {ranks} r WHERE {where}",
                    parameters,
                    (column, value) => column switch
                    {
                        "place" or "points" => Number(value),
                        "lastseen" => PluginDatabase.Time(value),
                        "rank.no" => RankNumber(setup, value),
                        _ => value?.ToString()
                    });
            }

            DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, setup.Zone));
            parameters["@today"] = Day(today);

            // Who finished the most missions, over the days K4 keeps
            if (list == TopList.Id && setup.Missions != null)
            {
                parameters["@since"] = Day(today.AddDays(-KeptDays));
                parameters["@yesterday"] = Day(today.AddDays(-1));
                string totals = $"(SELECT steam_id, COUNT(*) AS done FROM `{setup.Prefix}k4missions` WHERE completed <> 0 AND day >= @since GROUP BY steam_id)";
                string from = $"{totals} t JOIN {ranks} r ON r.steam_id = t.steam_id";
                if (search.Length > 0)
                {
                    var (like, steamId) = PluginDatabase.Search(search);
                    from += " WHERE r.name LIKE @like OR r.steam_id = @steamid";
                    parameters["@like"] = like;
                    parameters["@steamid"] = steamId;
                }
                return new DataQuery(
                    new() { new("place", "#", "number"), new("name", "Player"), new("steamid", "SteamID", "steamid"), new("completed", "Completed", "number"), new("streak", "Streak", "number") },
                    $"SELECT {Place}, p.name, p.steam_id AS steamid, p.done AS completed, " +
                    $"COALESCE((SELECT s.streak FROM `{setup.Prefix}k4missionstate` s WHERE s.steam_id = p.steam_id AND s.last_completed_day IN (@today, @yesterday)), 0) AS streak " +
                    $"FROM {Page($"SELECT t.steam_id, t.done, r.name FROM {from} ORDER BY t.done DESC, t.steam_id")} " +
                    $"LEFT JOIN {Above($"SELECT done AS score FROM {totals} b")} ON a.score > p.done " +
                    "GROUP BY p.steam_id, p.done, p.name ORDER BY p.done DESC, p.steam_id",
                    $"SELECT COUNT(*) FROM {from}",
                    parameters,
                    (column, value) => column is "place" or "completed" or "streak" ? Number(value) : value?.ToString());
            }

            // Every mission there is, easiest first, worded in the reader's language. Its rows are the parameters, so it's read
            // like the other lists
            if (list == PoolList.Id && setup.Missions is { Count: > 0 } pool)
            {
                int Order(Mission m) => Array.IndexOf(Difficulties, m.Difficulty) is var at && at >= 0 ? at : Difficulties.Length;
                var ids = pool.Keys.OrderBy(id => Order(pool[id])).ThenBy(id => pool[id].Reward).ThenBy(id => id, StringComparer.Ordinal).ToList();
                for (int i = 0; i < ids.Count; i++)
                {
                    parameters[$"@n{i}"] = i;
                    parameters[$"@m{i}"] = ids[i];
                }
                string rows = $"({string.Join(" UNION ALL ", ids.Select((_, i) => $"SELECT @n{i} AS n, @m{i} AS id"))}) p";
                Dictionary<string, string> words = Words(filter.Length == 0 ? "en" : filter), english = Words("en");
                DateOnly monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
                long tomorrow = Midnight(today.AddDays(1), setup.Zone), nextWeek = Midnight(monday.AddDays(7), setup.Zone);
                MissionCreditSettings? credits = _credits is { Enabled: true } on ? on : null;
                return new DataQuery(
                    new() { new("difficulty", "Difficulty"), new("mission", "Mission"), new("target", "Target", "number"), new("reward", "Points", "number"), new("credits", "Credits", "number") },
                    $"SELECT id AS difficulty, id AS mission, id AS target, id AS reward, id AS credits, id AS icon, id AS `ends.at` FROM {rows} ORDER BY n LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(*) FROM {rows}",
                    parameters,
                    (column, value) =>
                    {
                        if (pool.GetValueOrDefault(value?.ToString() ?? "") is not { } mission)
                            return null;
                        int? credit = credits == null ? null : mission.Difficulty switch
                        {
                            "easy" => credits.Easy, "medium" => credits.Medium, "hard" => credits.Hard, "weekly" => credits.Weekly, _ => 0
                        };
                        return column switch
                        {
                            "difficulty" => mission.Difficulty,
                            "mission" => Describe(mission, words, english),
                            "icon" => mission.Icon,
                            "target" => mission.Target.ToString(CultureInfo.InvariantCulture),
                            "reward" => mission.Reward.ToString(CultureInfo.InvariantCulture),
                            "credits" => credit?.ToString(CultureInfo.InvariantCulture),   // Only while the store pays for missions
                            "ends.at" => (mission.Difficulty == "weekly" ? nextWeek : tomorrow).ToString(CultureInfo.InvariantCulture),
                            _ => null
                        };
                    });
            }

            // Stats and achievements (K4SystemData.Stats.cs): the boards, and one player's
            if (StatsQuery(setup, list, filter, search, min) is { } stats)
                return stats;

            // The rest are one player's, by their exact SteamID64
            if (!PanelData.IsSteamId(search))
                return null;
            parameters["@steamid"] = search;

            if (list == PlayerList.Id)
            {
                // A streak is broken once a whole day passed without finishing every mission, as K4 counts it
                parameters["@yesterday"] = Day(today.AddDays(-1));
                string streak = setup.Missions == null ? "0"
                    : $"COALESCE((SELECT s.streak FROM `{setup.Prefix}k4missionstate` s WHERE s.steam_id = r.steam_id AND s.last_completed_day IN (@today, @yesterday)), 0)";
                return new DataQuery(
                    new() { new("steamid", "SteamID", "steamid"), new("place", "#", "number"), new("rank", "Rank"), new("points", "Points", "number"), new("next", "Next rank"), new("togo", "Points to go", "number"), new("streak", "Streak", "number") },
                    $"SELECT r.steam_id AS steamid, (SELECT COUNT(*) FROM {ranks} b WHERE b.points > r.points) + 1 AS place, r.`rank`, r.points, " +
                    $"r.points AS next, r.points AS togo, {streak} AS streak, r.`rank` AS `rank.no` FROM {ranks} r WHERE r.steam_id = @steamid LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(*) FROM {ranks} r WHERE r.steam_id = @steamid",
                    parameters,
                    (column, value) => column switch
                    {
                        "place" or "points" or "streak" => Number(value),
                        "next" => Next(setup, value)?.Name,
                        "rank.no" => RankNumber(setup, value),
                        "togo" => Next(setup, value) is { } next ? Number(next.Points - Convert.ToInt64(value)) : null,
                        _ => value?.ToString()
                    });
            }

            if (list is "missions" or "completed" && setup.Missions is { } missions)
            {
                bool completed = list == CompletedList.Id;
                // K4 stores the weekly mission under its week's Monday
                DateOnly monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
                parameters["@monday"] = Day(monday);
                long tomorrow = Midnight(today.AddDays(1), setup.Zone), nextWeek = Midnight(monday.AddDays(7), setup.Zone);
                Dictionary<string, string> words = Words(filter.Length == 0 ? "en" : filter), english = Words("en");
                parameters["@since"] = Day(today.AddDays(-KeptDays));
                string where = completed ? "steam_id = @steamid AND completed <> 0 AND day >= @since"
                    : "steam_id = @steamid AND ((day = @today AND slot < 3) OR (day = @monday AND slot = 3))";
                string table = $"`{setup.Prefix}k4missions`";
                return new DataQuery(
                    new() { new("steamid", "SteamID", "steamid"), new("difficulty", "Difficulty"), new("mission", "Mission"), new("progress", "Progress", "number"), new("target", "Target", "number"), new("reward", "Points", "number"), new("done", "Done") },
                    "SELECT steam_id AS steamid, slot AS difficulty, mission_id AS mission, progress, mission_id AS target, mission_id AS reward, completed AS done, day, mission_id AS icon, slot AS `ends.at` " +
                    $"FROM {table} WHERE {where} ORDER BY {(completed ? "day DESC, slot" : "slot")} LIMIT @limit OFFSET @offset",
                    $"SELECT COUNT(*) FROM {table} WHERE {where}",
                    parameters,
                    (column, value) =>
                    {
                        Mission? mission = column is "mission" or "target" or "reward" or "icon" ? missions.GetValueOrDefault(value?.ToString() ?? "") : null;
                        return column switch
                        {
                            "difficulty" => Convert.ToInt32(value) is var slot && slot >= 0 && slot < Difficulties.Length ? Difficulties[slot] : null,
                            "mission" => mission == null ? null : Describe(mission, words, english),   // Taken out of missions.jsonc since: not shown
                            "icon" => mission?.Icon,
                            "target" => mission?.Target.ToString(CultureInfo.InvariantCulture),
                            "reward" => mission?.Reward.ToString(CultureInfo.InvariantCulture),
                            "done" => Convert.ToInt32(value) != 0 ? "yes" : "",
                            "ends.at" => (Convert.ToInt32(value) == WeeklySlot ? nextWeek : tomorrow).ToString(CultureInfo.InvariantCulture),
                            _ => value?.ToString()
                        };
                    });
            }
            return null;
        }

        // Finished missions of these players since a day (yyyy-MM-dd), for the store's mission credits. Off the game thread
        public sealed record Finished(string SteamId, int Slot, string Id, string Day);

        public string Today() => DayOf(DateTime.UtcNow);
        public string DayOf(DateTime utc) => Day(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, _setup.Zone)));
        public static string Before(string day, int days) => Day(DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-days));

        public async Task<List<Finished>> FinishedAsync(PluginDatabase database, List<string> players, string since, CancellationToken stop)
        {
            Setup setup = _setup;
            if (setup.Missions == null || players.Count == 0)
                return new();
            // A weekly mission is stored under its Monday, so the week it started in counts too
            DateOnly start = DateOnly.ParseExact(since, "yyyy-MM-dd", CultureInfo.InvariantCulture), kept = DateOnly.ParseExact(Today(), "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-KeptDays);
            if (start < kept)
                start = kept;
            var parameters = new Dictionary<string, object?> { ["@since"] = Day(start), ["@monday"] = Day(start.AddDays(-(((int)start.DayOfWeek + 6) % 7))) };
            for (int i = 0; i < players.Count; i++)
                parameters[$"@p{i}"] = players[i];
            string from = $"FROM `{setup.Prefix}k4missions` WHERE completed <> 0 AND day >= IF(slot = {WeeklySlot}, @monday, @since) AND steam_id IN ({string.Join(", ", players.Select((_, i) => $"@p{i}"))})";
            var (rows, _) = await database.PageAsync($"SELECT steam_id AS steamid, slot, mission_id AS mission, DATE_FORMAT(day, '%Y-%m-%d') AS day {from} ORDER BY day LIMIT @limit OFFSET @offset",
                null, parameters, 1, 5000, (_, value) => Convert.ToString(value, CultureInfo.InvariantCulture), stop);
            return rows.Where(r => r["steamid"] != null && r["mission"] != null && r["day"] != null && int.TryParse(r["slot"], out _))
                .Select(r => new Finished(r["steamid"]!, int.Parse(r["slot"]!), r["mission"]!, r["day"]!)).ToList();
        }

        // The ranks in use, numbered from 1 by points as K4 numbers them for the scoreboard's emblems. Open: points alone reach
        // it (one that needs a permission isn't promised as the next)
        private static List<Rank> ReadRanks(JsonElement? settings)
        {
            if (PluginFile("ranks.jsonc") is not { } file)
                return new();
            string mode = settings is { } block ? PluginDatabase.Text(block, "mode") ?? "" : "";
            bool flagsOnly = mode.Equals("FlagsOnly", StringComparison.OrdinalIgnoreCase), noFlags = mode.Equals("NoFlags", StringComparison.OrdinalIgnoreCase);
            var ranks = new List<Rank>();
            foreach (JsonProperty entry in file.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Object || PluginDatabase.Text(entry.Value, "Name") is not { Length: > 0 } name
                    || !long.TryParse(PluginDatabase.Text(entry.Value, "Point"), out long points) || points < 0)   // The unranked one is -1
                    continue;
                bool flag = Value(entry.Value, "RequiredPermissions") is { ValueKind: JsonValueKind.Array } needs && needs.GetArrayLength() > 0;
                if (flag ? !noFlags : !flagsOnly)
                    ranks.Add(new Rank(name.Trim(), points, 0, !flag));
            }
            return ranks.OrderBy(r => r.Points).Select((r, i) => r with { Number = i + 1 }).ToList();
        }

        private static Rank? Next(Setup setup, object? points) => setup.Ranks.FirstOrDefault(r => r.Open && r.Points > Convert.ToInt64(points));

        // "0" for the unranked one; nothing for a rank that's no longer in ranks.jsonc
        private static string? RankNumber(Setup setup, object? name) =>
            setup.Ranks.FirstOrDefault(r => r.Name == name?.ToString()?.Trim()) is { } rank ? rank.Number.ToString(CultureInfo.InvariantCulture) : null;

        // missions.jsonc, with each difficulty's reward from the config unless a mission has its own
        private static Dictionary<string, Mission> ReadMissions(JsonElement? settings)
        {
            var rewards = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["easy"] = 150, ["medium"] = 300, ["hard"] = 600, ["weekly"] = 2500 };   // K4's defaults
            if (settings is { } block && Block(block, "rewards") is { } own)
                foreach (string difficulty in Difficulties)
                    if (int.TryParse(PluginDatabase.Text(own, difficulty), out int points))
                        rewards[difficulty] = points;

            var missions = new Dictionary<string, Mission>();
            if (PluginFile("missions.jsonc") is { } file)
                foreach (JsonProperty entry in file.EnumerateObject())
                    if (entry.Value.ValueKind == JsonValueKind.Object && PluginDatabase.Text(entry.Value, "Type") is { } type && int.TryParse(PluginDatabase.Text(entry.Value, "Target"), out int target))
                        missions[entry.Name.Trim()] = new Mission(type, target,
                            type == "LongRangeKills" ? PluginDatabase.Text(entry.Value, "Distance") ?? "30" : Weapon(PluginDatabase.Text(entry.Value, "Weapon") ?? ""),
                            int.TryParse(PluginDatabase.Text(entry.Value, "Reward"), out int reward) ? reward : rewards.GetValueOrDefault(PluginDatabase.Text(entry.Value, "Difficulty") ?? ""),
                            Icon(type, PluginDatabase.Text(entry.Value, "Weapon")), (PluginDatabase.Text(entry.Value, "Difficulty") ?? "").Trim().ToLowerInvariant());
            return missions;
        }

        // CS2's icon for what a mission counts, as K4's own menu picks it: a killfeed weapon or an interface icon by its name
        // in the game, "dn_" before the killfeed's signs (the panel's tools/GameArt fetches these)
        private static string Icon(string type, string? weapon) => type switch
        {
            "Kills" => "kill", "Headshots" => "kill_headshot", "KnifeKills" => "knife", "GrenadeKills" => "hegrenade", "NoscopeKills" or "SniperKills" => "awp",
            "WeaponKills" => weapon?.Trim().ToLowerInvariant().Replace("weapon_", "") ?? "kill",
            "Assists" => "stat_assists", "FlashAssists" => "flashbang_assist", "Mvps" => "stat_mvps", "RoundWins" => "trophy", "BombPlants" => "bomb_c4",
            "BombDefuses" => "defuser", "HostageRescues" => "hostage_rescued", "PlaytimeMinutes" => "clock", "MatchesPlayed" => "play", "MatchWins" => "winner_ribbon",
            "WallbangKills" => "dn_penetrate", "SmokeKills" => "dn_smoke_kill", "JumpKills" => "dn_inairkill", "BlindKills" => "dn_blind_kill",
            "LongRangeKills" => "crosshair", "ZeusKills" => "taser", "OpeningKills" => "first_person", "ClutchWins" => "multipleenemieshere",
            "RoundKills" => "icon_star_multi", "SurviveRounds" => "shield", "PistolKills" => "deagle", "SmgKills" => "mp9", "ShotgunKills" => "nova",
            "RifleKills" => "ak47", "Damage" => "health", "LifeKills" => "dn_domination", "RevengeKills" => "dn_revenge",
            "PlaytimeHours" => "clock", "MissionStreak" => "icon_star", _ => "mission_star"   // The last two: achievements only
        };

        // "Get 10 kills with the AWP", in K4's own words: "mission.weapon-kills" for WeaponKills
        private static string Describe(Mission mission, Dictionary<string, string> words, Dictionary<string, string> english)
        {
            string key = "mission." + (mission.Type == "PlaytimeMinutes" ? "playtime" : Capital().Replace(mission.Type, "-$0").TrimStart('-').ToLowerInvariant());
            string? text = words.GetValueOrDefault(key) ?? english.GetValueOrDefault(key);
            try
            {
                return text == null ? $"{mission.Type}: {mission.Target}" : string.Format(CultureInfo.InvariantCulture, ChatColour().Replace(text, ""), mission.Target, mission.Detail).Trim();
            }
            catch (FormatException)
            {
                return $"{mission.Type}: {mission.Target}";
            }
        }

        // K4's own translations for a panel language, read again when the file changes. On the game thread
        private Dictionary<string, string> Words(string language)
        {
            string name = $"lang/{(language == "zh-Hans" ? "zh-CN" : language)}.json";
            if (!Languages.Contains(language) || Find(name) is not { } path)
                return new();
            DateTime written = File.GetLastWriteTimeUtc(path);
            if (_words.TryGetValue(language, out var kept) && kept.Written == written)
                return kept.Words;
            var words = PluginFile(name) is { } file
                ? file.EnumerateObject().Where(p => (p.Name.StartsWith("mission.", StringComparison.Ordinal) || p.Name.StartsWith("achievement.", StringComparison.Ordinal))
                    && p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!)
                : new Dictionary<string, string>();
            _words[language] = (written, words);
            return words;
        }

        // Missions name a weapon as the game does, or a part of it ("m4a1" is both M4s)
        private static string Weapon(string name) => name.Trim().ToLowerInvariant().Replace("weapon_", "") switch
        {
            "ak47" => "AK-47", "m4a1" => "M4", "m4a1_silencer" => "M4A1-S", "deagle" => "Desert Eagle", "elite" => "Dual Berettas", "fiveseven" => "Five-SeveN",
            "glock" => "Glock-18", "galilar" => "Galil AR", "mac10" => "MAC-10", "mp5sd" => "MP5-SD", "ump45" => "UMP-45", "bizon" => "PP-Bizon", "mag7" => "MAG-7",
            "negev" => "Negev", "sawedoff" => "Sawed-Off", "tec9" => "Tec-9", "taser" => "Zeus x27", "hkp2000" => "P2000", "nova" => "Nova", "scar20" => "SCAR-20",
            "sg556" => "SG 553", "ssg08" => "SSG 08", "usp_silencer" => "USP-S", "cz75a" => "CZ75-Auto", "revolver" => "R8 Revolver", "knife" => "Knife",
            var other => other.ToUpperInvariant()
        };

        // As K4 reads missions.timezone: a name, UTC, or an offset such as "+03:00"; one the server doesn't know is UTC
        private static TimeZoneInfo Zone(string? name)
        {
            string value = name?.Trim() ?? "Europe/Istanbul";   // K4's default
            if (value.Length == 0 || value.Equals("UTC", StringComparison.OrdinalIgnoreCase))
                return TimeZoneInfo.Utc;
            try
            {
                if (value[0] is '+' or '-')
                    return TimeSpan.TryParseExact(value[1..], new[] { "hh\\:mm", "h\\:mm", "hh", "h" }, CultureInfo.InvariantCulture, out TimeSpan offset)
                        ? TimeZoneInfo.CreateCustomTimeZone(value, value[0] == '-' ? -offset : offset, value, value) : TimeZoneInfo.Utc;
                return TimeZoneInfo.FindSystemTimeZoneById(value);
            }
            catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
            {
                return TimeZoneInfo.Utc;
            }
        }

        // When a day starts there, in Unix seconds (some zones skip midnight when the clocks change)
        private static long Midnight(DateOnly day, TimeZoneInfo zone)
        {
            DateTime start = day.ToDateTime(TimeOnly.MinValue);
            while (zone.IsInvalidTime(start))
                start = start.AddMinutes(30);
            return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(start, zone)).ToUnixTimeSeconds();
        }

        private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        private static string Number(object? value) => Convert.ToInt64(value).ToString("N0", CultureInfo.InvariantCulture);

        // A board's places, on every MySQL and MariaDB (window functions like RANK() need MySQL 8 or MariaDB 10.2): the page
        // is cut first (p), and the players with each higher score are counted in one pass (a), not once per row. A place is
        // one more than everyone above, so ties share it, as RANK() gives
        private const string Place = "CAST(1 + COALESCE(SUM(a.players), 0) AS SIGNED) AS place";
        private static string Page(string select) => $"({select} LIMIT @limit OFFSET @offset) p";
        private static string Above(string scores) => $"(SELECT score, COUNT(*) AS players FROM ({scores}) s GROUP BY score) a";

        // K4 reads its settings' names in any case
        private static JsonElement? Value(JsonElement block, string name)
        {
            foreach (JsonProperty property in block.EnumerateObject())
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return property.Value;
            return null;
        }

        private static JsonElement? Block(JsonElement block, string name) => Value(block, name) is { ValueKind: JsonValueKind.Object } found ? found : null;
        private static bool Off(JsonElement? modules, string name) => modules is { } block && Value(block, name) is { ValueKind: JsonValueKind.False };

        // ranks.jsonc, missions.jsonc and lang/ are in the plugin's own folder (which may be under disabled, when it was loaded from there)
        private string? Find(string name) => new[] { Folder, Path.Combine("disabled", Folder) }
            .Select(folder => Path.Combine(PluginDatabase.CssRoot, "plugins", folder, name)).FirstOrDefault(File.Exists);

        private static JsonElement? PluginFile(string name) =>
            PluginDatabase.ReadConfig($"../plugins/K4-System/{name}", $"../plugins/disabled/K4-System/{name}") is { ValueKind: JsonValueKind.Object } file ? file : null;

        [GeneratedRegex("[A-Z]")] private static partial Regex Capital();
        [GeneratedRegex(@"\{[a-zA-Z]+\}")] private static partial Regex ChatColour();
    }
}
