using System.Globalization;
using GameModeManager.Integrations.K4System;
using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Integrations;

// K4-System's ranks, missions and achievements: its table prefix becomes part of the queries, so only a safe one is taken,
// and everything else (searches, mission and achievement ids from its files) goes in as parameters
public sealed class K4SystemTests : IDisposable
{
    private const string SteamId = "76561198000000000";
    private const string Hostile = "x'); DROP TABLE k4ranks; --";
    private readonly CssFolder _css = new();

    public void Dispose() => _css.Dispose();

    private (K4SystemData K4, string? Problem) Connect(string storage, string more = "")
    {
        _css.Write("configs/plugins/K4-System/k4-system.jsonc", $$"""
            {
              // K4's own config has comments
              "storage": {{storage}},
              {{more}}
              "version": 1,
            }
            """);
        var k4 = new K4SystemData();
        return (k4, k4.Connect().Problem);
    }

    private static string MySql(string prefix) =>
        $$"""{ "type": "mysql", "host": "db", "port": 3306, "database": "k4", "username": "k4", "password": "pw", "table-prefix": "{{prefix}}" }""";

    [Theory]
    [InlineData("k4`; DROP TABLE x; --")]
    [InlineData("k4`")]
    [InlineData("srv 1")]
    [InlineData("srv-1")]
    [InlineData("srv.1")]
    [InlineData("srv\\u00fc")]                      // A letter that isn't ASCII, as JSON escapes it
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456")] // 33 characters
    public void RefusesTablePrefixesThatArentPlainNames(string prefix) =>
        Assert.Equal("K4-System's table-prefix can only have letters, digits and _.", Connect(MySql(prefix)).Problem);

    [Fact]
    public void UsesAPlainTablePrefix()
    {
        var (k4, problem) = Connect(MySql("Srv_1"));
        Assert.Null(problem);
        Assert.Equal("`Srv_1k4ranks`", k4.ProbeTable);
        Assert.Equal("k4-Srv_1", k4.Identity("k4"));       // Servers with another prefix keep other data in the same database

        (k4, problem) = Connect(MySql(""));
        Assert.Null(problem);
        Assert.Equal("`k4ranks`", k4.ProbeTable);
        Assert.Equal("k4", k4.Identity("k4"));
    }

    [Theory]
    [InlineData("""{ "type": "sqlite" }""", "keeps its data in SQLite")]
    [InlineData("""{ "host": "db", "database": "k4", "username": "k4" }""", "keeps its data in SQLite")]
    [InlineData("""{ "type": "MySQL" }""", "has no database settings")]
    [InlineData("\"mysql\"", "wasn't found or isn't valid JSON")]
    public void SaysWhyItCantBeRead(string storage, string problem) => Assert.Contains(problem, Connect(storage).Problem);

    [Fact]
    public void SaysWhenRanksAreOff() =>
        Assert.Equal("Ranks are off in K4-System's config.", Connect(MySql(""), """ "modules": { "ranks": false }, """).Problem);

    [Fact]
    public void OffersTheListsOfTheModulesThatAreOn()
    {
        var (k4, _) = Connect(MySql(""), """ "modules": { "Missions": false, "stats": false }, """);
        Assert.Equal(new[] { "ranks", "player" }, k4.Lists.Select(l => l.Id));

        _css.Write("plugins/K4-System/missions.jsonc", """{ "kills_easy": { "Type": "Kills", "Target": 10, "Difficulty": "easy" } }""");
        _css.Write("plugins/K4-System/achievements.jsonc", """{ "first_blood": { "Type": "OpeningKills", "Goal": 1 } }""");
        (k4, _) = Connect(MySql(""));
        Assert.Equal(new[] { "ranks", "player", "missions", "completed", "top", "pool", "stats", "statboard", "kdboard", "hsboard", "achievements", "allachievements" }, k4.Lists.Select(l => l.Id));
    }

    // The lists in K4SystemData.Stats.cs take their languages from K4SystemData.cs: static fields in two files of a partial
    // class, which the compiler sets up in the order it reads the files
    [Fact]
    public void OffersLanguagesOnEveryWordedList()
    {
        _css.Write("plugins/K4-System/missions.jsonc", """{ "kills_easy": { "Type": "Kills", "Target": 10, "Difficulty": "easy" } }""");
        _css.Write("plugins/K4-System/achievements.jsonc", """{ "first_blood": { "Type": "OpeningKills", "Goal": 1 } }""");
        var (k4, _) = Connect(MySql(""));
        foreach (string id in new[] { "missions", "completed", "pool", "achievements", "allachievements" })
        {
            PanelDataList list = k4.Lists.Single(l => l.Id == id);
            Assert.NotNull(list.Filters);
            Assert.Equal(13, list.Filters.Count);
            Assert.Contains("zh-Hans", list.Filters);
        }
    }

    [Theory]
    [InlineData("ranks")]
    [InlineData("top")]
    [InlineData("statboard")]
    [InlineData("kdboard")]
    [InlineData("hsboard")]
    public void SearchesOnlyThroughParameters(string list)
    {
        _css.Write("plugins/K4-System/missions.jsonc", """{ "kills_easy": { "Type": "Kills", "Target": 10, "Difficulty": "easy" } }""");
        var (k4, _) = Connect(MySql("srv_"));
        DataQuery query = k4.Query(list, "", Hostile)!;
        Assert.DoesNotContain(Hostile, query.Select);
        Assert.DoesNotContain(Hostile, query.Count);
        Assert.Equal("%x'); DROP TABLE k4ranks; --%", query.Parameters["@like"]);
        Assert.Contains("`srv_k4", query.Select);
    }

    [Theory]
    [InlineData("player")]
    [InlineData("missions")]
    [InlineData("completed")]
    [InlineData("stats")]
    [InlineData("achievements")]
    public void ReadsOnePlayersListsOnlyBySteamId(string list)
    {
        _css.Write("plugins/K4-System/missions.jsonc", """{ "kills_easy": { "Type": "Kills", "Target": 10, "Difficulty": "easy" } }""");
        _css.Write("plugins/K4-System/achievements.jsonc", """{ "first_blood": { "Type": "OpeningKills", "Goal": 1 } }""");
        var (k4, _) = Connect(MySql(""));
        Assert.Null(k4.Query(list, "", Hostile));
        Assert.Null(k4.Query(list, "", "nick"));
        DataQuery query = k4.Query(list, "", SteamId)!;
        Assert.Equal(SteamId, query.Parameters["@steamid"]);
        Assert.DoesNotContain(SteamId, query.Select);
    }

    // K4 lets the database stamp these, in the database's own time zone: read as moments, so the panel gets UTC whatever that is
    [Theory]
    [InlineData("ranks", "r.lastseen", "lastseen")]
    [InlineData("statboard", "s.lastseen", "lastseen")]
    [InlineData("kdboard", "s.lastseen", "lastseen")]
    [InlineData("hsboard", "s.lastseen", "lastseen")]
    [InlineData("achievements", "a.unlocked_at", "unlocked")]
    public void ReadsTheDatabasesTimesAsMoments(string list, string stamped, string column)
    {
        _css.Write("plugins/K4-System/achievements.jsonc", """{ "first_blood": { "Type": "OpeningKills", "Goal": 1 } }""");
        var (k4, _) = Connect(MySql(""));
        DataQuery query = k4.Query(list, "", list == "achievements" ? SteamId : "")!;
        Assert.Contains($"CAST(UNIX_TIMESTAMP({stamped}) AS SIGNED)", query.Select);
        Assert.DoesNotContain(stamped, query.Select.Replace($"UNIX_TIMESTAMP({stamped})", ""));
        Assert.Equal("time", query.Columns.Single(c => c.Key == column).Kind);
        Assert.Equal("2026-01-02 03:04", query.Format(column, 1767323040L));
        Assert.Equal("", query.Format(column, null));
    }

    // Mission and achievement ids come from K4's files, which anyone with FTP access edits: they're parameters too
    [Fact]
    public void PutsIdsFromK4sFilesInParameters()
    {
        _css.Write("plugins/K4-System/missions.jsonc", $$"""{ "{{Hostile}}": { "Type": "Kills", "Target": 10, "Difficulty": "easy" } }""");
        _css.Write("plugins/K4-System/achievements.jsonc", $$"""{ "{{Hostile}}": { "Type": "Kills", "Goal": 5 } }""");
        var (k4, _) = Connect(MySql(""));
        foreach (string list in new[] { "pool", "allachievements" })
        {
            DataQuery query = k4.Query(list, "en", "")!;
            Assert.DoesNotContain(Hostile, query.Select);
            Assert.Contains(Hostile, query.Parameters.Values);
        }
        DataQuery achievements = k4.Query("achievements", "en", SteamId)!;
        Assert.DoesNotContain(Hostile, achievements.Select);
        Assert.Contains(Hostile, achievements.Parameters.Values);
    }

    // A board cuts its page first and counts the players above in one pass, not once for every row, and needs no window
    // functions (MySQL 5.7, MariaDB 10.1). A search still shows each player's place on the whole board
    [Theory]
    [InlineData("ranks", "points")]
    [InlineData("top", "done")]
    [InlineData("statboard", "kills")]
    [InlineData("kdboard", "rate")]
    [InlineData("hsboard", "rate")]
    public void BoardsCountThePlayersAboveOnce(string list, string score)
    {
        _css.Write("plugins/K4-System/missions.jsonc", """{ "kills_easy": { "Type": "Kills", "Target": 10, "Difficulty": "easy" } }""");
        var (k4, _) = Connect(MySql("srv_"));
        foreach (string search in new[] { "", "nick" })
        {
            string select = k4.Query(list, "", search)!.Select;
            Assert.StartsWith("SELECT CAST(1 + COALESCE(SUM(a.players), 0) AS SIGNED) AS place, ", select);
            Assert.Contains(" LIMIT @limit OFFSET @offset) p LEFT JOIN (SELECT score, COUNT(*) AS players FROM (SELECT ", select);
            Assert.Contains($" GROUP BY score) a ON a.score > p.{score} GROUP BY p.", select);
            Assert.DoesNotContain(" OVER ", select);
            Assert.Equal(1, select.Split("@limit").Length - 1);
            // The players above are everyone's, not only those the search found
            string above = select[select.IndexOf("LEFT JOIN", StringComparison.Ordinal)..];
            Assert.DoesNotContain("@like", above);
        }
    }

    // K/D and HS% rank only players with the kills the panel asks for (its Site settings), sent as a parameter; the rate is
    // the database's own decimal, so a place and the order agree, and players above are counted with the same minimum
    [Theory]
    [InlineData("kdboard", "s.kills / GREATEST(s.deaths, 1) AS rate", "SELECT kills / GREATEST(deaths, 1) AS score FROM `srv_k4stats` WHERE kills >= @min")]
    [InlineData("hsboard", "s.headshots / s.kills AS rate", "SELECT headshots / kills AS score FROM `srv_k4stats` WHERE kills >= @min")]
    public void RateBoardsRankOnlyPlayersWithEnoughKills(string list, string rate, string above)
    {
        var (k4, _) = Connect(MySql("srv_"));
        DataQuery query = k4.Query(list, "", "", new PanelCommand { Args = new() { ["min"] = "250" } })!;
        Assert.Equal(250, query.Parameters["@min"]);
        Assert.Contains(rate, query.Select);
        Assert.Contains("WHERE s.kills >= @min ORDER BY rate DESC, s.kills DESC, s.steam_id LIMIT @limit OFFSET @offset) p", query.Select);
        Assert.Contains(above, query.Select);
        Assert.EndsWith("ORDER BY p.rate DESC, p.kills DESC, p.steamid", query.Select);
        Assert.Equal("SELECT COUNT(*) FROM `srv_k4stats` s WHERE s.kills >= @min", query.Count);
        Assert.DoesNotContain("250", query.Select);
        // The kills board's columns, so the panel shows them the same way
        Assert.Equal(k4.Query("statboard", "", "")!.Columns.Select(c => c.Key), query.Columns.Select(c => c.Key));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("100000", 100000)]
    [InlineData("25", 25)]
    [InlineData("", 100)]
    [InlineData("0", 100)]
    [InlineData("-5", 100)]
    [InlineData("+5", 100)]
    [InlineData(" 50", 100)]
    [InlineData("100001", 100)]
    [InlineData("1e3", 100)]
    [InlineData("50; DROP TABLE k4stats", 100)]
    public void TakesAPlainMinimumOnly(string min, int expected) => Assert.Equal(expected, K4SystemData.Minimum(min));

    // An older panel sends no minimum: 100 kills
    [Fact]
    public void RateBoardsNeedAHundredKillsUnlessAsked()
    {
        var (k4, _) = Connect(MySql(""));
        Assert.Equal(100, k4.Query("kdboard", "", "")!.Parameters["@min"]);
        Assert.Equal(100, k4.Query("hsboard", "", "", new PanelCommand())!.Parameters["@min"]);
    }

    [Fact]
    public void RateBoardsNeedTheStatsModule()
    {
        var (k4, _) = Connect(MySql(""), """ "modules": { "stats": false }, """);
        Assert.Null(k4.Query("kdboard", "", ""));
        Assert.Null(k4.Query("hsboard", "", ""));
    }

    [Fact]
    public void OffersOnlyItsOwnLists()
    {
        var (k4, _) = Connect(MySql(""), """ "modules": { "missions": false }, """);
        Assert.Null(k4.Query("bans", "", ""));
        Assert.Null(k4.Query("pool", "", ""));   // Missions are off
    }

    // Days are yyyy-MM-dd, as K4 stores them, whatever the server's culture
    [Theory]
    [InlineData("2026-03-01", 1, "2026-02-28")]
    [InlineData("2024-03-01", 1, "2024-02-29")]
    [InlineData("2026-01-01", 14, "2025-12-18")]
    [InlineData("2026-06-15", 0, "2026-06-15")]
    public void CountsDaysBack(string day, int days, string expected)
    {
        Assert.Equal(expected, K4SystemData.Before(day, days));
        using var scope = new CultureScope("ar-SA");
        Assert.Equal(expected, K4SystemData.Before(day, days));
    }

    [Fact]
    public void RefusesDaysInAnotherFormat() => Assert.Throws<FormatException>(() => K4SystemData.Before("01/03/2026", 1));
}
