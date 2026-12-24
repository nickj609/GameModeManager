using System.Text.Json;
using GameModeManager.Common;
using GameModeManager.Tests.Support;
using MySqlConnector;

namespace GameModeManager.Tests.Common;

// How GameModeManager finds and limits other plugins' databases, and the formatting the panel's tables share
public class PluginDatabaseTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static MySqlConnectionStringBuilder Parts(PluginDatabase database) => new(database.ConnectionString);

    // LIKE's wildcards and its escape character are searched for as they are; the text itself only ever goes in a parameter
    [Theory]
    [InlineData("nick", "%nick%")]
    [InlineData("100%", "%100\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    [InlineData("back\\slash", "%back\\\\slash%")]
    [InlineData("\\%", "%\\\\\\%%")]
    [InlineData("' OR '1'='1", "%' OR '1'='1%")]
    [InlineData("", "%%")]
    public void SearchEscapesLikeWildcards(string search, string like)
    {
        var (actual, steamId) = PluginDatabase.Search(search);
        Assert.Equal(like, actual);
        Assert.Equal(search, steamId);
    }

    [Fact]
    public void FindsSettingsAtTheTopOrInABlock()
    {
        var (top, problem) = PluginDatabase.FromConfig(Json("""{ "DatabaseHost": "db.local", "DatabasePort": 3307, "DatabaseName": "game", "DatabaseUser": "gmm", "DatabasePassword": "pw" }"""), "Plugin", "file.json");
        Assert.Null(problem);
        MySqlConnectionStringBuilder parts = Parts(top!);
        Assert.Equal("db.local", parts.Server);
        Assert.Equal(3307u, parts.Port);
        Assert.Equal("game", parts.Database);
        Assert.Equal("gmm", parts.UserID);
        Assert.Equal("pw", parts.Password);

        // Names in any case, in a block one level down, the port as text, and no password
        var (nested, _) = PluginDatabase.FromConfig(Json("""{ "Version": 3, "Database": { "host": "10.0.0.2", "port": "3308", "database": "sa", "username": "root" } }"""), "Plugin", "file.json");
        parts = Parts(nested!);
        Assert.Equal("10.0.0.2", parts.Server);
        Assert.Equal(3308u, parts.Port);
        Assert.Equal("sa", parts.Database);
        Assert.Equal("root", parts.UserID);
        Assert.Equal("", parts.Password);
    }

    [Theory]
    [InlineData("""{ "Host": "db", "Database": "x", "User": "u", "Port": "0" }""")]
    [InlineData("""{ "Host": "db", "Database": "x", "User": "u", "Port": "not a port" }""")]
    [InlineData("""{ "Host": "db", "Database": "x", "User": "u" }""")]
    public void UsesMySqlsPortWhenThereIsNone(string config) =>
        Assert.Equal(3306u, Parts(PluginDatabase.FromConfig(Json(config), "Plugin", "file.json").Database!).Port);

    [Theory]
    [InlineData("""{ "DatabaseType": "SQLite", "DatabaseHost": "db", "DatabaseName": "x", "DatabaseUser": "u" }""", "uses a SQLite database")]
    [InlineData("""{ "Connection": { "Driver": "postgresql", "Host": "db", "Database": "x", "User": "u" } }""", "uses a postgresql database")]
    [InlineData("""{ "DatabaseHost": "", "DatabaseName": "x", "DatabaseUser": "u" }""", "has no database settings")]
    [InlineData("""{ "DatabaseHost": "db", "DatabaseName": "x" }""", "has no database settings")]
    [InlineData("""{ "DatabaseHost": true, "DatabaseName": "x", "DatabaseUser": "u" }""", "has no database settings")]
    [InlineData("""[ 1, 2 ]""", "wasn't found or isn't valid JSON")]
    public void SaysWhyThereIsNoDatabase(string config, string problem)
    {
        var (database, actual) = PluginDatabase.FromConfig(Json(config), "Plugin", "file.json");
        Assert.Null(database);
        Assert.Contains(problem, actual);
    }

    [Theory]
    [InlineData("MySQL")]
    [InlineData("mysql")]
    [InlineData("MariaDB")]
    public void AcceptsMySqlAndMariaDb(string type) =>
        Assert.NotNull(PluginDatabase.FromConfig(Json($$"""{ "DatabaseType": "{{type}}", "DatabaseHost": "db", "DatabaseName": "x", "DatabaseUser": "u" }"""), "Plugin", "file.json").Database);

    [Fact]
    public void SaysWhenTheConfigIsMissing() =>
        Assert.Contains("wasn't found", PluginDatabase.FromConfig(null, "Plugin", "file.json").Problem);

    // A password or name with the connection string's own separators can't add settings to it
    [Fact]
    public void KeepsSpecialCharactersInsideTheirSetting()
    {
        PluginDatabase database = PluginDatabase.FromParts("db", 3306, "game;Server=elsewhere", "user\"name", "p@ss;word='x\";Port=1");
        MySqlConnectionStringBuilder parts = Parts(database);
        Assert.Equal("db", parts.Server);
        Assert.Equal(3306u, parts.Port);
        Assert.Equal("game;Server=elsewhere", parts.Database);
        Assert.Equal("user\"name", parts.UserID);
        Assert.Equal("p@ss;word='x\";Port=1", parts.Password);
    }

    // GameModeManager's own limits replace whatever a plugin's connection string asks for
    [Fact]
    public void PutsItsOwnLimitsOnAConnectionString()
    {
        PluginDatabase database = PluginDatabase.FromConnectionString(
            "Server=db;Database=x;User ID=u;Password=p;AllowLoadLocalInfile=true;AllowUserVariables=true;Maximum Pool Size=100;Connection Timeout=60;Default Command Timeout=600")!;
        MySqlConnectionStringBuilder parts = Parts(database);
        Assert.False(parts.AllowLoadLocalInfile);
        Assert.False(parts.AllowUserVariables);
        Assert.Equal(3u, parts.MaximumPoolSize);
        Assert.Equal(5u, parts.ConnectionTimeout);
        Assert.Equal(8u, parts.DefaultCommandTimeout);
        Assert.True(parts.Pooling);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Data Source=simpleadmin.db;Cache=Shared")]   // SQLite's: not a MySQL setting
    public void HasNoDatabaseForOtherConnectionStrings(string? connectionString) =>
        Assert.Null(PluginDatabase.FromConnectionString(connectionString));

    [Fact]
    public void ReadsTextAndNumbersByAnyOfTheirNames()
    {
        JsonElement block = Json("""{ "HOST": "db", "Port": 3306, "Flag": true, "List": [1], "Empty": "" }""");
        Assert.Equal("db", PluginDatabase.Text(block, "Host"));
        Assert.Equal("3306", PluginDatabase.Text(block, "DatabasePort", "port"));
        Assert.Null(PluginDatabase.Text(block, "Flag"));
        Assert.Null(PluginDatabase.Text(block, "List"));
        Assert.Equal("", PluginDatabase.Text(block, "Empty"));
        Assert.Null(PluginDatabase.Text(block, "Missing"));
    }

    [Theory]
    [InlineData(0L, "Permanent")]
    [InlineData(-5L, "Permanent")]
    [InlineData(1L, "1 min")]
    [InlineData(45L, "45 min")]
    [InlineData(60L, "1 hour")]
    [InlineData(120L, "2 hours")]
    [InlineData(90L, "90 min")]
    [InlineData(1440L, "1 day")]
    [InlineData(10080L, "7 days")]
    [InlineData("30", "30 min")]
    [InlineData("soon", "soon")]
    [InlineData(null, "")]
    public void WritesLengths(object? minutes, string text) => Assert.Equal(text, PluginDatabase.Minutes(minutes));

    [Fact]
    public void WritesTimes()
    {
        using var scope = new CultureScope("en-US");
        Assert.Equal("", PluginDatabase.Time(null));
        Assert.Equal("2026-01-02 03:04", PluginDatabase.Time(new DateTime(2026, 1, 2, 3, 4, 5)));
        Assert.Equal("2026-01-02 03:04", PluginDatabase.Time(1767323040L));   // Unix seconds, UTC
        Assert.Equal("2026-01-02 03:04", PluginDatabase.Time(1767323040));
        Assert.Equal("Never", PluginDatabase.Time(0L));
        Assert.Equal("Never", PluginDatabase.Time(-1));
        Assert.Equal("later", PluginDatabase.Time("later"));
    }

    // The panel reads these times back as they are. CounterStrikeSharp sets the server's culture from core.json
    // (ServerLanguage), and a culture with another calendar writes another year: Thai is 543 years ahead.
    [Theory]
    [InlineData("th-TH")]
    [InlineData("fa-IR")]
    public void WritesTimesTheSameInEveryCulture(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("2026-01-02 03:04", PluginDatabase.Time(new DateTime(2026, 1, 2, 3, 4, 5)));
        Assert.Equal("2026-01-02 03:04", PluginDatabase.Time(1767323040L));
    }
}

// Panel.DatabaseTls is a static setting, so these don't run beside the other tests
[CollectionDefinition(nameof(DatabaseTlsCollection), DisableParallelization = true)]
public class DatabaseTlsCollection
{
}

[Collection(nameof(DatabaseTlsCollection))]
public class DatabaseTlsTests
{
    [Theory]
    [InlineData("None", false, MySqlSslMode.None)]
    [InlineData("Preferred", false, MySqlSslMode.Preferred)]
    [InlineData("None", true, MySqlSslMode.Required)]
    [InlineData("Preferred", true, MySqlSslMode.Required)]
    [InlineData("VerifyFull", true, MySqlSslMode.VerifyFull)]   // A plugin's own stricter setting is kept
    [InlineData("VerifyCA", false, MySqlSslMode.VerifyCA)]
    public void RequireTlsOnlyMakesTheConnectionStricter(string sslMode, bool requireTls, MySqlSslMode expected)
    {
        bool before = PluginDatabase.RequireTls;
        try
        {
            PluginDatabase.RequireTls = requireTls;
            PluginDatabase database = PluginDatabase.FromConnectionString($"Server=db;Database=x;User ID=u;SslMode={sslMode}")!;
            Assert.Equal(expected, new MySqlConnectionStringBuilder(database.ConnectionString).SslMode);
        }
        finally
        {
            PluginDatabase.RequireTls = before;
        }
    }

    [Fact]
    public void FromPartsPrefersTlsAndRequiresItWhenAsked()
    {
        bool before = PluginDatabase.RequireTls;
        try
        {
            PluginDatabase.RequireTls = false;
            Assert.Equal(MySqlSslMode.Preferred, new MySqlConnectionStringBuilder(PluginDatabase.FromParts("db", 3306, "x", "u", "p").ConnectionString).SslMode);
            PluginDatabase.RequireTls = true;
            Assert.Equal(MySqlSslMode.Required, new MySqlConnectionStringBuilder(PluginDatabase.FromParts("db", 3306, "x", "u", "p").ConnectionString).SslMode);
        }
        finally
        {
            PluginDatabase.RequireTls = before;
        }
    }

    // A request's reads stop at the budget and say so, while a stop from outside (GameModeManager unloading) stays a stop
    [Fact]
    public async Task ReadsStopAtTheBudget()
    {
        Assert.Equal(TimeSpan.FromSeconds(12), PluginDatabase.Budget);   // Under the panel's 15 s wait

        Assert.Equal(3, await PluginDatabase.WithinAsync(_ => Task.FromResult(3), TimeSpan.FromSeconds(5), CancellationToken.None));

        var late = await Assert.ThrowsAsync<TimeoutException>(() =>
            PluginDatabase.WithinAsync(async within => { await Task.Delay(Timeout.Infinite, within); return 0; }, TimeSpan.FromMilliseconds(50), CancellationToken.None));
        Assert.Equal("The database didn't answer within 0 seconds.", late.Message);

        using var unload = new CancellationTokenSource();
        unload.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PluginDatabase.WithinAsync(async within => { await Task.Delay(Timeout.Infinite, within); return 0; }, TimeSpan.FromSeconds(5), unload.Token));

        // Several reads share one budget: the second one doesn't get a fresh 12 s
        int reads = 0;
        await Assert.ThrowsAsync<TimeoutException>(() => PluginDatabase.WithinAsync<int>(async within =>
        {
            for (; ; reads++)
                await Task.Delay(30, within);
        }, TimeSpan.FromMilliseconds(100), CancellationToken.None));
        Assert.InRange(reads, 0, 10);
    }
}
