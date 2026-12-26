using GameModeManager.Common;
using GameModeManager.Integrations.MOTDManager;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Integrations;

// MOTDManager's config file, read for the pages' rows in !game: the same pages and commands MOTDManager itself accepts
public sealed class MotdPagesTests : IDisposable
{
    private const string ConfigFile = "configs/plugins/MOTDManager/MOTDManager.json";
    private readonly CssFolder _css = new();

    public void Dispose() => _css.Dispose();

    private List<string> Read(string config)
    {
        _css.Write(ConfigFile, config);
        return MotdPages.Parse(PluginDatabase.ReadConfig("plugins/MOTDManager/MOTDManager.json"));
    }

    [Fact]
    public void TakesEachPagesFirstCommand()
    {
        Assert.Equal(new[] { "motd", "rules" }, Read("""
            {
              // The old MOTD window
              "Layout": "motd",
              "Pages": [
                { "File": "motd.md", "Commands": [ "motd", "welcome" ], "ShowOnJoin": "always" },
                { "File": "quiet.md", "Commands": [] },
                { "File": "rules.md", "Commands": [ "rules", ], },
              ],
            }
            """));
    }

    [Fact]
    public void LeavesOutWhatMotdManagerLeavesOut()
    {
        Assert.Equal(new[] { "rules", "info", "third" }, Read("""
            {
              "Pages": [
                { "File": "rules.md", "Commands": [ "agree", "!Rules", "help" ] },
                { "File": "RULES.md", "Commands": [ "again" ] },
                { "File": "../other.md", "Commands": [ "other" ] },
                { "File": "notes.txt", "Commands": [ "notes" ] },
                { "File": "info.md", "Commands": [ "help", "css_info" ] },
                { "File": "third.md", "Commands": [ "bad name", 5, null, "/third" ] },
                { "Commands": [ "nofile" ] },
                { "File": "none.md", "Commands": "none" },
                "text"
              ]
            }
            """));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"Pages\": [")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{ \"Pages\": null }")]
    [InlineData("{ \"Pages\": {} }")]
    public void ABrokenFileHasNoPages(string config) => Assert.Empty(Read(config));

    [Fact]
    public void AMissingFileHasNoPages() => Assert.Empty(MotdPages.Parse(PluginDatabase.ReadConfig("plugins/MOTDManager/missing.json")));

    [Theory]
    [InlineData("rules", "rules")]
    [InlineData(" !Rules ", "rules")]
    [InlineData("/rules", "rules")]
    [InlineData("CSS_rules", "rules")]
    [InlineData("!css_server_info", "server_info")]
    [InlineData("two words", "")]
    [InlineData("rules;quit", "")]
    [InlineData("r\u00e8gles", "")]
    [InlineData("css_", "")]
    [InlineData("!", "")]
    public void NormalizesCommands(string typed, string command) => Assert.Equal(command, MotdPages.Normalize(typed));

    [Theory]
    [InlineData("motd", "MOTD")]
    [InlineData("info", "Info")]
    [InlineData("server_info", "Server info")]
    [InlineData("_", "_")]
    [InlineData("a_very_long_command_name_here", "A very long command name")]
    public void NamesRowsAfterTheCommand(string command, string label)
    {
        Assert.Equal(label, MotdPages.Label(command));
        Assert.True(label.Length <= 24);
    }
}
