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
        Assert.Equal(new[] { "ranks", "player", "missions", "completed", "top", "pool", "stats", "statboard", "achievements", "allachievements" }, k4.Lists.Select(l => l.Id));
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
