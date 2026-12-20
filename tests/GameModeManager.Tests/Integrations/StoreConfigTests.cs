using System.Collections;
using GameModeManager.Integrations.Store;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Integrations;

// cs2-store's config.toml, read without a TOML library: one setting by its name, the table names that become part of the
// store's queries (so only plain names are taken), and the [Credits."..."] tables of what players earn
public class StoreConfigTests
{
    private static string? Setting(string config, string name) => Hidden.Call<string?>(typeof(StoreData), "Setting", config, name);

    private static string Table(string config) => Hidden.Call<string>(typeof(StoreData), "Table", config, "StorePlayersName", "store_players");

    [Theory]
    [InlineData("StorePlayersName = \"players\"", "players")]
    [InlineData("  StorePlayersName\t=\t\"players\"  ", "players")]
    [InlineData("StorePlayersName = players # a comment", "players")]
    [InlineData("StorePlayersName = \"two words\"", "two words")]
    [InlineData("StorePlayersName = \"\"", "")]
    [InlineData("Other = 1\nStorePlayersName = \"second\"\r\nMore = 2", "second")]
    [InlineData("# StorePlayersName = \"commented\"", null)]
    [InlineData("StorePlayersNameOld = \"other\"", null)]
    [InlineData("MyStorePlayersName = \"other\"", null)]
    [InlineData("", null)]
    public void ReadsOneSettingByItsName(string config, string? value) => Assert.Equal(value, Setting(config, "StorePlayersName"));

    [Theory]
    [InlineData("StorePlayersName = \"store_players_2\"", "store_players_2")]
    [InlineData("StorePlayersName = \"Players\"", "Players")]
    [InlineData("StorePlayersName = \"players`; DROP TABLE store_items; --\"", "store_players")]
    [InlineData("StorePlayersName = \"players` WHERE 1=1 OR `x\"", "store_players")]
    [InlineData("StorePlayersName = \"db.players\"", "store_players")]
    [InlineData("StorePlayersName = \"pl\u00e4yers\"", "store_players")]
    [InlineData("StorePlayersName = \"\"", "store_players")]
    [InlineData("", "store_players")]
    public void TakesOnlyPlainTableNames(string config, string table) => Assert.Equal(table, Table(config));

    [Fact]
    public void TakesTableNamesUpTo64Characters()
    {
        Assert.Equal(new string('p', 64), Table($"StorePlayersName = \"{new string('p', 64)}\""));
        Assert.Equal("store_players", Table($"StorePlayersName = \"{new string('p', 65)}\""));
    }

    [Fact]
    public void ReadsWhatPlayersEarn()
    {
        const string config = """
            [Credits."default"]
            AmountActive = 10
            AmountInActive = 2
            AmountKill = 5
            IntervalActiveInActive = 120

            [Credits."@css/vip"]
            AmountActive = 20

            [Credits . "#donors"]
            AmountKill = 8

            [Credits."someone"]
            AmountActive = 99

            [Other]
            AmountActive = 1000
            """;
        object earning = Hidden.Call<object>(typeof(StoreData), "ReadEarning", config);
        Assert.Equal(120, Hidden.Property<int>(earning, "Every"));
        // A table without an amount takes the default's; one that's neither a flag nor a group isn't used
        Assert.Equal(new[] { "default 10 2 5", "@css/vip 20 2 5", "#donors 10 2 8" }, Rules(earning));
    }

    [Fact]
    public void EarnsEveryMinuteUnlessToldOtherwise()
    {
        object earning = Hidden.Call<object>(typeof(StoreData), "ReadEarning", "[Credits.\"default\"]\nIntervalActiveInActive = 0\n");
        Assert.Equal(60, Hidden.Property<int>(earning, "Every"));
        Assert.Equal(new[] { "default 0 0 0" }, Rules(earning));
        Assert.Empty(Rules(Hidden.Call<object>(typeof(StoreData), "ReadEarning", "")));
    }

    private static List<string> Rules(object earning) =>
        Hidden.Property<IEnumerable>(earning, "Rules").Cast<object>()
            .Select(r => $"{Hidden.Property<string>(r, "Who")} {Hidden.Property<int>(r, "Active")} {Hidden.Property<int>(r, "Idle")} {Hidden.Property<int>(r, "Kill")}").ToList();
}
