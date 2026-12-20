using GameModeManager.Common;
using GameModeManager.Integrations.GG1MapChooser;
using GameModeManager.Maps;
using GameModeManager.Modes;
using GameModeManager.Settings;
using GameModeManager.Shared.Models;
using GameModeManager.Tests.Support;
using GameModeManager.Votes;

namespace GameModeManager.Tests.Common;

// Small pieces of logic that many features lean on
public class HelperTests
{
    // "// applies: ..." in a setting's cfg
    [Theory]
    [InlineData(null, SettingApplies.Now)]
    [InlineData("", SettingApplies.Now)]
    [InlineData("now", SettingApplies.Now)]
    [InlineData("next round", SettingApplies.NextRound)]
    [InlineData("  Next Round  ", SettingApplies.NextRound)]
    [InlineData("restart", SettingApplies.Restart)]
    [InlineData("match restart", SettingApplies.Restart)]
    [InlineData("next match", SettingApplies.Restart)]
    [InlineData("map change", SettingApplies.MapChange)]
    [InlineData("MAP", SettingApplies.MapChange)]
    public void ReadsWhenASettingApplies(string? text, SettingApplies applies) => Assert.Equal(applies, SettingAppliesText.Parse(text));

    [Theory]
    [InlineData("casual.cfg", "casual")]
    [InlineData("warmup/dm.cfg", "warmup/dm")]
    [InlineData("casual", "casual")]
    [InlineData("casual.cfg.cfg", "casual.cfg")]
    [InlineData(".cfg", "")]
    public void RemovesTheCfgExtension(string file, string name) => Assert.Equal(name, PluginExtensions.RemoveCfgExtension(file));

    [Fact]
    public void ShufflesInPlaceKeepingEveryItem()
    {
        var items = Enumerable.Range(1, 50).ToList();
        IList<int> shuffled = PluginExtensions.Shuffle(new Random(1), items);
        Assert.Same(items, shuffled);
        Assert.Equal(Enumerable.Range(1, 50), shuffled.Order());
        Assert.NotEqual(Enumerable.Range(1, 50), shuffled);
        Assert.Empty(PluginExtensions.Shuffle(new Random(1), new List<int>()));
        Assert.Equal(new[] { 7 }, PluginExtensions.Shuffle(new Random(1), new List<int> { 7 }));
    }

    // A plugin is named by its module name or its file name, in any case
    [Theory]
    [InlineData("MatchZy", true)]
    [InlineData("matchzy", true)]
    [InlineData("MatchZy.dll", false)]
    [InlineData("matchzy_plugin", true)]
    [InlineData("Match", false)]
    [InlineData("", false)]
    public void MatchesPluginsByEitherName(string name, bool matches) =>
        Assert.Equal(matches, new LoadedPlugins.Info("MatchZy", "MatchZy_Plugin").Matches(name));

    // css_gmm_status and CI check the members GameModeManager reaches in other plugins by reflection
    [Fact]
    public void FindsMissingReflectedMembers()
    {
        List<string> missing = ReflectedMembers.Missing(typeof(Map).Assembly, new[] { "Map", "DisplayName", "WorkshopId", "Build", "NoSuchMember" });
        Assert.Equal(new[] { "NoSuchMember" }, missing);
        Assert.Empty(ReflectedMembers.Missing(typeof(Map).Assembly, Array.Empty<string>()));
    }

    // !changemode <mode> <map>: the map by its name, display name or workshop ID, never a partial match
    [Theory]
    [InlineData("de_dust2", "de_dust2")]
    [InlineData("DE_DUST2", "de_dust2")]
    [InlineData("Dust II", "de_dust2")]
    [InlineData("3070290240", "awp_lego")]
    [InlineData("awp_lego", "awp_lego")]
    [InlineData("dust", null)]
    [InlineData("de_dust", null)]
    [InlineData("-1", null)]   // Game maps have the workshop ID -1
    [InlineData("0", null)]
    [InlineData("", null)]
    public void FindsAModesMapByNameOrWorkshopId(string name, string? found)
    {
        IMode mode = new Mode("Casual", "casual.cfg", new HashSet<IMapGroup>
        {
            new MapGroup("mg_casual", new HashSet<IMap> { new Map("de_dust2", "Dust II"), new Map("awp_lego", 3070290240, "Lego"), new Map("de_mirage") })
        });
        Assert.Equal(found, Hidden.Call<IMap?>(typeof(ModeCommands), "FindMap", mode, name)?.Name);
    }

    // !question "Best map?" dust2 mirage: quoted words stay together
    [Theory]
    [InlineData("\"Best map?\" dust2 mirage", new[] { "Best map?", "dust2", "mirage" })]
    [InlineData("Restart now?", new[] { "Restart", "now?" })]
    [InlineData("  spaced   out  ", new[] { "spaced", "out" })]
    [InlineData("\"unclosed quote here", new[] { "unclosed quote here" })]
    [InlineData("\"\" \"  \" a", new[] { "a" })]
    [InlineData("", new string[0])]
    public void SplitsVoteQuestions(string text, string[] arguments) =>
        Assert.Equal(arguments, Hidden.Call<List<string>>(typeof(QuestionVote), "SplitArguments", text));
}
