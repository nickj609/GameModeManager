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
