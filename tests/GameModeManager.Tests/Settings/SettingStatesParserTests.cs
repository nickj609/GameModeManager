using GameModeManager.Settings;
using GameModeManager.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameModeManager.Tests.Settings;

// How SettingStates reads a setting's cfg files to know what they set. Only files without "exec" are read here: exec looks
// in the server's cfg folder.
public sealed class SettingStatesParserTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "gmm-tests", Guid.NewGuid().ToString("N"));

    public SettingStatesParserTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private sealed record Read(Dictionary<string, string> ConVars, Dictionary<string, bool> Plugins, bool LeavesCheatsOn);

    private Read ReadCfg(string text)
    {
        string path = Path.Combine(_folder, "setting.cfg");
        File.WriteAllText(path, text);
        var states = new SettingStates(null!, NullLogger<SettingStates>.Instance);
        object checks = Hidden.New(typeof(SettingStates), "Checks");
        Hidden.Call(states, "ReadFile", path, checks, new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0);
        return new Read(Hidden.Field<Dictionary<string, string>>(checks, "ConVars"), Hidden.Field<Dictionary<string, bool>>(checks, "Plugins"),
            Hidden.Field<bool>(checks, "LeavesCheatsOn"));
    }

    [Fact]
    public void ReadsConVarsAsTheConsoleDoes()
    {
        Read read = ReadCfg("""
            // Bunny hopping
            sv_autobunnyhopping 1
            sv_enablebunnyhopping "1" // with a comment after
            mp_roundtime 2.5; mp_freezetime 3
            hostname "Fun; games // and more"
            sv_tags "a//b"
              mp_maxrounds   24
            echo
            mp_restartgame 1
            mp_warmup_end
            """);
        Assert.Equal("1", read.ConVars["sv_autobunnyhopping"]);
        Assert.Equal("1", read.ConVars["sv_enablebunnyhopping"]);
        Assert.Equal("2.5", read.ConVars["mp_roundtime"]);
        Assert.Equal("3", read.ConVars["mp_freezetime"]);
        Assert.Equal("Fun; games // and more", read.ConVars["hostname"]);
        Assert.Equal("a//b", read.ConVars["sv_tags"]);
        Assert.Equal("24", read.ConVars["mp_maxrounds"]);
        // A command with nothing after it, and values that trigger something and go back, aren't states
        Assert.False(read.ConVars.ContainsKey("echo"));
        Assert.False(read.ConVars.ContainsKey("mp_restartgame"));
        Assert.False(read.ConVars.ContainsKey("mp_warmup_end"));
        Assert.Empty(read.Plugins);
        Assert.False(read.LeavesCheatsOn);
    }

    [Fact]
    public void KeepsTheLastValueAFileSets()
    {
        Read read = ReadCfg("mp_maxrounds 30\nMP_MAXROUNDS 24\n");
        Assert.Equal("24", Assert.Single(read.ConVars).Value);
    }

    [Fact]
    public void ReadsDelayedCommands()
    {
        Read read = ReadCfg("exec_after_delay 2 \"mp_maxrounds 30; mp_halftime 1\"\nexec_after_delay 1 bot_quota 5\nEXEC_AFTER_DELAY 0.5 \"sv_cheats 1\"");
        Assert.Equal("30", read.ConVars["mp_maxrounds"]);
        Assert.Equal("1", read.ConVars["mp_halftime"]);
        Assert.Equal("5", read.ConVars["bot_quota"]);
        Assert.True(read.LeavesCheatsOn);
    }

    [Fact]
    public void ReadsPluginLoadsAndUnloads()
    {
        Read read = ReadCfg("""
            css_plugins load "plugins/RockTheVote/RockTheVote.dll"
            css_plugins START Deathmatch
            css_plugins unload MatchZy.dll
            css_plugins stop "K4-System"
            css_plugins list
            css_plugins reload Other
            """);
        Assert.True(read.Plugins["RockTheVote"]);
        Assert.True(read.Plugins["Deathmatch"]);
        Assert.False(read.Plugins["matchzy"]);
        Assert.False(read.Plugins["K4-System"]);
        Assert.Equal(4, read.Plugins.Count);
    }

    // sv_cheats left on lets every player use cheat commands, so a setting that does it asks first
    [Theory]
    [InlineData("sv_cheats 1", true)]
    [InlineData("sv_cheats true", true)]
    [InlineData("sv_cheats \"1\"", true)]
    [InlineData("sv_cheats 0", false)]
    [InlineData("sv_cheats 1\nsv_cheats 0", false)]
    [InlineData("sv_cheats 0; sv_cheats 1", true)]
    [InlineData("// sv_cheats 1", false)]
    [InlineData("say \"sv_cheats 1\"", false)]
    public void KnowsWhenCheatsStayOn(string cfg, bool on) => Assert.Equal(on, ReadCfg(cfg).LeavesCheatsOn);

    [Fact]
    public void ReadsAFileOnce()
    {
        string path = Path.Combine(_folder, "once.cfg");
        File.WriteAllText(path, "mp_maxrounds 24");
        var states = new SettingStates(null!, NullLogger<SettingStates>.Instance);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        object first = Hidden.New(typeof(SettingStates), "Checks"), second = Hidden.New(typeof(SettingStates), "Checks");
        Hidden.Call(states, "ReadFile", path, first, visited, 0);
        Hidden.Call(states, "ReadFile", path, second, visited, 0);
        Hidden.Call(states, "ReadFile", Path.Combine(_folder, "missing.cfg"), second, visited, 0);
        Assert.Single(Hidden.Field<Dictionary<string, string>>(first, "ConVars"));
        Assert.Empty(Hidden.Field<Dictionary<string, string>>(second, "ConVars"));
    }

    [Theory]
    [InlineData("mp_x 1 // note", "mp_x 1 ")]
    [InlineData("say \"//not a comment\" // a comment", "say \"//not a comment\" ")]
    [InlineData("// all of it", "")]
    [InlineData("a/b", "a/b")]
    [InlineData("/", "/")]
    [InlineData("", "")]
    public void StripsComments(string line, string kept) => Assert.Equal(kept, Hidden.Call<string>(typeof(SettingStates), "StripComment", line));

    [Theory]
    [InlineData("a 1; b 2", new[] { "a 1", " b 2" })]
    [InlineData("say \"x;y\"; b 2", new[] { "say \"x;y\"", " b 2" })]
    [InlineData("a 1;", new[] { "a 1", "" })]
    [InlineData("", new[] { "" })]
    public void SplitsCommandsOutsideQuotes(string line, string[] commands) =>
        Assert.Equal(commands, Hidden.Call<IEnumerable<string>>(typeof(SettingStates), "SplitCommands", line));

    [Theory]
    [InlineData("a  \"b c\"  d", new[] { "a", "b c", "d" })]
    [InlineData("hostname \"\"", new[] { "hostname", "" })]
    [InlineData("  ", new string[0])]
    public void SplitsWordsAsTheConsoleDoes(string command, string[] words) =>
        Assert.Equal(words, Hidden.Call<List<string>>(typeof(SettingStates), "Words", command));

    [Theory]
    [InlineData("1", "1.000000", true)]
    [InlineData("1", "true", true)]
    [InlineData("0", "FALSE", true)]
    [InlineData("\"1\"", " 1 ", true)]
    [InlineData("0.00005", "0", true)]
    [InlineData("1", "1.001", false)]
    [InlineData("1e3", "1000", true)]
    [InlineData("Hello", "hello", true)]
    [InlineData("de_dust2", "de_inferno", false)]
    [InlineData("1,5", "1.5", false)]
    [InlineData("", "0", false)]
    public void ComparesValuesAsTheGameStoresThem(string actual, string expected, bool same)
    {
        Assert.Equal(same, Hidden.Call<bool>(typeof(SettingStates), "SameValue", actual, expected));
        // The same on a server whose culture writes 1,5
        using var scope = new CultureScope("de-DE");
        Assert.Equal(same, Hidden.Call<bool>(typeof(SettingStates), "SameValue", actual, expected));
    }
}
