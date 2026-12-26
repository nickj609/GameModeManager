using GameModeManager.Common;
using GameModeManager.Integrations.SimpleAdmin;
using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Integrations;

// CS2-SimpleAdmin's lists for the Moderation page: fixed SELECTs, with what's searched for only in parameters
public sealed class SimpleAdminQueryTests : IDisposable
{
    private const string SteamId = "76561198000000000";
    private const string Hostile = "x' OR '1'='1'; DROP TABLE sa_bans; -- %_";
    private readonly CssFolder _css = new();

    public void Dispose() => _css.Dispose();

    [Theory]
    [InlineData("bans")]
    [InlineData("mutes")]
    [InlineData("warns")]
    [InlineData("admins")]
    [InlineData("evaders")]
    public void SearchesOnlyThroughParameters(string list)
    {
        DataQuery query = new SimpleAdminData().Query(list, "active", Hostile)!;
        Assert.DoesNotContain(Hostile, query.Select);
        Assert.DoesNotContain(Hostile, query.Count);
        Assert.Equal("%x' OR '1'='1'; DROP TABLE sa\\_bans; -- \\%\\_%", query.Parameters["@like"]);
        Assert.Equal(Hostile, query.Parameters["@steamid"]);
        Assert.EndsWith("LIMIT @limit OFFSET @offset", query.Select);
    }

    // A ban says which server issued it (sa_servers' address, what the panel matches with each server's ServerKey), and only
    // that: sa_servers also holds each server's RCON password
    [Fact]
    public void BansSayWhichServerIssuedThem()
    {
        var simpleAdmin = new SimpleAdminData();
        string bans = simpleAdmin.Query("bans", "all", "")!.Select;
        Assert.Contains("(SELECT s.address FROM sa_servers s WHERE s.id = sa_bans.server_id) AS origin", bans);
        Assert.DoesNotContain("rcon", bans, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("origin", simpleAdmin.Query("mutes", "all", "")!.Select);
        Assert.DoesNotContain("origin", simpleAdmin.Query("warns", "all", "")!.Select);
    }

    [Theory]
    [InlineData("bans", "sa_bans")]
    [InlineData("mutes", "sa_mutes")]
    [InlineData("warns", "sa_warns")]
    public void ShowsActiveOnesUnlessAskedForAll(string list, string table)
    {
        var simpleAdmin = new SimpleAdminData();
        DataQuery active = simpleAdmin.Query(list, "active", "")!;
        Assert.Contains($"FROM {table} WHERE status = 'ACTIVE'", active.Select);
        // Not one past its end that SimpleAdmin hasn't marked yet; a permanent one (0) has no end
        Assert.Contains("AND (duration = 0 OR DATE_ADD(created, INTERVAL duration MINUTE) > @now)", active.Select);
        Assert.InRange((DateTime)Assert.Single(active.Parameters).Value!, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow);
        DataQuery all = simpleAdmin.Query(list, "all", "")!;
        Assert.Contains($"FROM {table} WHERE 1=1", all.Select);
        Assert.Empty(all.Parameters);
        // Only mutes have a type (mute, gag, silence)
        Assert.Equal(list == "mutes", active.Columns.Any(c => c.Key == "type"));
    }

    // SimpleAdmin's times are in its Timezone: a ban made just now looked hours old, so "active" left a short one out
    [Theory]
    [InlineData("America/New_York")]
    [InlineData("Asia/Tokyo")]
    [InlineData("UTC")]
    public void ReadsTimesInSimpleAdminsOwnTimeZone(string id)
    {
        _css.Write("configs/plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.json",
            $$"""{ "Timezone": "{{id}}", "DatabaseConfig": { "DatabaseType": "MySQL", "DatabaseHost": "db", "DatabaseName": "sa", "DatabaseUser": "u", "DatabasePassword": "p" } }""");
        var simpleAdmin = new SimpleAdminData();
        Assert.Null(simpleAdmin.Connect().Problem);
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(id));
        DataQuery bans = simpleAdmin.Query("bans", "active", "")!;
        Assert.InRange((DateTime)bans.Parameters["@now"]!, local.AddMinutes(-1), local.AddMinutes(1));

        // The panel shows it in UTC, and counts its end from that
        var issued = new DateTime(2026, 1, 15, 20, 0, 0);
        string expected = id switch { "America/New_York" => "2026-01-16 01:00", "Asia/Tokyo" => "2026-01-15 11:00", _ => "2026-01-15 20:00" };
        Assert.Equal(expected, bans.Format("created", issued));
        Assert.Equal(expected, simpleAdmin.Query("admins", "all", "")!.Format("ends", issued));
    }

    [Theory]
    [InlineData("""{ "Timezone": "Nowhere/None" }""")]
    [InlineData("""{ "Timezone": "" }""")]
    [InlineData("{}")]
    public void AnUnknownTimeZoneIsUtc(string config) =>
        Assert.Equal(TimeZoneInfo.Utc, SimpleAdminData.Zone(System.Text.Json.JsonDocument.Parse(config).RootElement));

    // The IP list is stamped by the database, in its own time zone: read as a moment, and a ban's time is moved from SimpleAdmin's
    // clock to the database's before the two are compared
    [Theory]
    [InlineData("America/New_York")]
    [InlineData("UTC")]
    public void ComparesTheIpListWithBansInTheDatabasesTime(string id)
    {
        _css.Write("configs/plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.json",
            $$"""{ "Timezone": "{{id}}", "DatabaseConfig": { "DatabaseType": "MySQL", "DatabaseHost": "db", "DatabaseName": "sa", "DatabaseUser": "u", "DatabasePassword": "p" } }""");
        var simpleAdmin = new SimpleAdminData();
        Assert.Null(simpleAdmin.Connect().Problem);

        DataQuery evaders = simpleAdmin.Query("evaders", "", "")!;
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(id));
        Assert.InRange((DateTime)evaders.Parameters["@now"]!, local.AddMinutes(-1), local.AddMinutes(1));
        foreach (string sql in new[] { evaders.Select, evaders.Count })
        {
            Assert.Contains("o.used_at >= x.created + INTERVAL TIMESTAMPDIFF(SECOND, @now, NOW()) SECOND", sql);
            Assert.Contains("used_at >= NOW() - INTERVAL 30 DAY", sql);
        }
        foreach (DataQuery query in new[] { evaders, simpleAdmin.Query("linked", "", SteamId)! })
        {
            Assert.Contains("CAST(UNIX_TIMESTAMP(MAX(o.used_at)) AS SIGNED) AS lastseen", query.Select);
            Assert.Equal("2026-01-02 03:04", query.Format("lastseen", 1767323040L));
        }
    }

    // 02:30 on the night New York's clocks go forward never was: no error for a row that says so
    [Fact]
    public void ATimeTheClocksSkippedStillReads() =>
        Assert.Equal(new DateTime(2026, 3, 8, 7, 30, 0), PluginDatabase.ToUtc(new DateTime(2026, 3, 8, 2, 30, 0), TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));

    [Fact]
    public void FindsLinkedAccountsOnlyBySteamId()
    {
        var simpleAdmin = new SimpleAdminData();
        Assert.Null(simpleAdmin.Query("linked", "", Hostile));
        Assert.Null(simpleAdmin.Query("linked", "", "nick"));
        DataQuery query = simpleAdmin.Query("linked", "", SteamId)!;
        Assert.Equal(76561198000000000UL, query.Parameters["@steamid"]);
        Assert.DoesNotContain(SteamId, query.Select);
    }

    [Fact]
    public void OffersOnlyItsOwnLists()
    {
        var simpleAdmin = new SimpleAdminData();
        Assert.Null(simpleAdmin.Query("sa_bans", "", ""));
        Assert.Null(simpleAdmin.Query("bans; DROP TABLE sa_bans", "", ""));
        Assert.NotNull(simpleAdmin.Query("groups", "", ""));
    }

    // The linked accounts follow SimpleAdmin's own multi-account check
    [Fact]
    public void LeavesOutLinkedAccountsWhileSimpleAdminDoesntCheckThem()
    {
        _css.Write("configs/plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.json",
            """{ "CheckMultiAccountsByIp": false, "DatabaseConfig": { "DatabaseType": "MySQL", "DatabaseHost": "db", "DatabaseName": "sa", "DatabaseUser": "u", "DatabasePassword": "p" } }""");
        var simpleAdmin = new SimpleAdminData();
        var (database, problem) = simpleAdmin.Connect();
        Assert.Null(problem);
        Assert.NotNull(database);
        Assert.DoesNotContain(simpleAdmin.Lists, l => l.Id is "linked" or "evaders");
        Assert.Null(simpleAdmin.Query("linked", "", SteamId));
        Assert.Null(simpleAdmin.Query("evaders", "", ""));
    }

    [Fact]
    public void RefusesSqlite()
    {
        _css.Write("configs/plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.json",
            """{ "DatabaseConfig": { "DatabaseType": "SQLite", "SqliteFilePath": "cs2-simpleadmin.sqlite" } }""");
        var (database, problem) = new SimpleAdminData().Connect();
        Assert.Null(database);
        Assert.Contains("MySQL and MariaDB only", problem);
    }
}
