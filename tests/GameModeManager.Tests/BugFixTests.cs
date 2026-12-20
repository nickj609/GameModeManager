using System.Text.Json;
using System.Text.Json.Nodes;
using CounterStrikeSharp.API.Core;
using GameModeManager.Configuration;
using GameModeManager.Integrations.GG1MapChooser;
using GameModeManager.Panel;
using GameModeManager.Rotation;
using Microsoft.Extensions.Logging;

namespace GameModeManager.Tests;

// Regression tests for bugs found in the code review: only the parts that run without a game server
public class BugFixTests
{
    // css_timelimit true 0 said the time limit was on, though 0 is no limit
    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("")]
    public void TimeLimitSecondsMustBeAboveZero(string text) => Assert.False(TimeLimitCommands.TryParseSeconds(text, out _));

    [Fact]
    public void TimeLimitSecondsAreRead()
    {
        Assert.True(TimeLimitCommands.TryParseSeconds("1200", out int seconds));
        Assert.Equal(1200, seconds);
    }

    // The arms race vote went by the top scorer's kills, but the score counts assists too, so the kill leader could be missed
    [Fact]
    public void ArmsRaceVoteGoesByMostKills() => Assert.True(MapChooserVote.LeaderReached(new[] { 13, 12 }, 13));

    [Theory]
    [InlineData(new[] { 12, 11 }, 13)]
    [InlineData(new int[0], 13)]
    [InlineData(new[] { 20 }, 0)]
    public void ArmsRaceVoteWaitsForTheKills(int[] kills, int needed) => Assert.False(MapChooserVote.LeaderReached(kills, needed));

    // A new install's panel console is off, and the panel is told how to turn it on
    [Fact]
    public void PanelConsoleIsOffByDefault() => Assert.False(new Config().Panel.Console);

    [Fact]
    public void PanelConsoleOffSaysHowToTurnItOn()
    {
        var (target, problem) = PanelConsole.Where(false);
        Assert.Null(target);
        Assert.NotNull(problem);
        Assert.Contains("Panel.Console", problem);
        Assert.Contains("-usercon", problem);
        Assert.Contains("rcon_password", problem);
    }

    // A missing settings folder stopped the plugin loading (and the error named the wrong folder)
    [Fact]
    public void MissingSettingsFolderIsMade()
    {
        string root = TempFolder();
        try
        {
            string folder = Path.Combine(root, "cfg", "settings");
            var logger = new ListLogger();
            Assert.True(ConfigFiles.EnsureSettingsFolder(folder, logger));
            Assert.True(Directory.Exists(folder));
            Assert.Equal(new[] { LogLevel.Warning }, logger.Levels);

            // Already there: nothing to say
            logger.Levels.Clear();
            Assert.True(ConfigFiles.EnsureSettingsFolder(folder, logger));
            Assert.Empty(logger.Levels);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void SettingsFolderThatCantBeMadeIsAWarning()
    {
        string root = TempFolder();
        try
        {
            string file = Path.Combine(root, "cfg");
            File.WriteAllText(file, "");
            var logger = new ListLogger();
            Assert.False(ConfigFiles.EnsureSettingsFolder(Path.Combine(file, "settings"), logger));
            Assert.Equal(new[] { LogLevel.Warning }, logger.Levels);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    // ConfigUpgrade wrote GameModeManager.json in place. An older file without Panel.Console gets the new default (off);
    // one that has it keeps its value.
    [Theory]
    [InlineData("""{ "Version": 18, "Panel": { "Enabled": true } }""", false)]
    [InlineData("""{ "Version": 18, "Panel": { "Enabled": true, "Console": true } }""", true)]
    public void ConfigUpgradeAddsSettingsAndKeepsValues(string json, bool console)
    {
        // Where ConfigUpgrade looks, as on a server: configs/plugins/<name> beside CounterStrikeSharp's own folder
        string name = "GmmBugFixTests" + (console ? "On" : "Off");
        string folder = Path.Combine(new FileInfo(typeof(BasePlugin).Assembly.Location).Directory!.Parent!.FullName, "configs", "plugins", name);
        string path = Path.Combine(folder, name + ".json");
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(path, json);
            Config config = JsonSerializer.Deserialize<Config>(json, ReadOptions)!;
            var logger = new ListLogger();

            ConfigUpgrade.Run(name, config, logger);

            Assert.DoesNotContain(LogLevel.Warning, logger.Levels);
            Assert.False(File.Exists(path + ".tmp"));
            Assert.Equal(json, File.ReadAllText(path + ".v18.bak"));
            var file = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!;
            Assert.Equal(new Config().Version, (int)file["Version"]!);
            Assert.True((bool)file["Panel"]!["Enabled"]!);
            Assert.Equal(console, (bool)file["Panel"]!["Console"]!);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // Define helpers
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true
    };

    private static string TempFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gmm-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    // Keeps the level of each message logged
    private sealed class ListLogger : ILogger
    {
        public List<LogLevel> Levels { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}
