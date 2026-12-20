using GameModeManager.Configuration;

namespace GameModeManager.Tests.Configuration;

// The optional "// key: value" header of a setting or action cfg
public sealed class ConfigMetadataTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "gmm-tests", Guid.NewGuid().ToString("N"));

    public ConfigMetadataTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private ConfigMetadata Read(string text)
    {
        string path = Path.Combine(_folder, "setting.cfg");
        File.WriteAllText(path, text);
        return ConfigMetadata.Read(path);
    }

    [Fact]
    public void ReadsTheHeader()
    {
        ConfigMetadata header = Read("""
            // name: Swap teams
            // permission: @css/generic
            // setting: Round time
            // value: 2:30 minutes
            // group: Bots
            // applies: next round
            // conflicts: MatchZy
            // requires: CS2-SimpleAdmin_FunCommands
            // vote: false
            mp_swapteams
            """);
        Assert.Equal("Swap teams", header.Name);
        Assert.Equal("@css/generic", header.Permission);
        Assert.Equal("Round time", header.Setting);
        Assert.Equal("2:30 minutes", header.Value);   // Only the first colon ends the key
        Assert.Equal("Bots", header.Group);
        Assert.Equal("next round", header.Applies);
        Assert.Equal("MatchZy", header.Conflicts);
        Assert.Equal("CS2-SimpleAdmin_FunCommands", header.Requires);
        Assert.False(header.Vote);
    }

    [Fact]
    public void StopsAtTheFirstCommand()
    {
        ConfigMetadata header = Read("// name: Before\n\n   \nbot_kick\n// permission: @css/root\n");
        Assert.Equal("Before", header.Name);
        Assert.Null(header.Permission);
    }

    [Fact]
    public void ReadsKeysInAnyCaseAndKeepsTheFirstValue()
    {
        ConfigMetadata header = Read("//NAME:First\n  //   Name :   Second   \n// Permission:\n// permission: @css/ban\n");
        Assert.Equal("First", header.Name);
        Assert.Equal("@css/ban", header.Permission);   // An empty value doesn't count
    }

    [Fact]
    public void SkipsOtherComments()
    {
        ConfigMetadata header = Read("// Turns bunny hopping on\n// see https://example.com\n// name: Bhop\n// mp_x: 1\nsv_autobunnyhopping 1");
        Assert.Equal("Bhop", header.Name);
        Assert.Null(header.Value);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("yes", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    [InlineData("0", false)]
    public void ReadsVote(string value, bool vote) => Assert.Equal(vote, Read($"// vote: {value}\n").Vote);

    [Fact]
    public void HasNothingForAFileWithoutAHeader()
    {
        ConfigMetadata header = Read("sv_cheats 1\n// name: Too late\n");
        Assert.Null(header.Name);
        Assert.Null(header.Vote);
    }

    [Fact]
    public void HasNothingForAMissingFile()
    {
        ConfigMetadata header = ConfigMetadata.Read(Path.Combine(_folder, "missing.cfg"));
        Assert.Null(header.Name);
        Assert.Null(header.Vote);
    }

    // Some editors save a byte order mark, and some cfgs come from Windows
    [Fact]
    public void ReadsFilesWithAByteOrderMarkAndWindowsLineEndings()
    {
        string path = Path.Combine(_folder, "bom.cfg");
        File.WriteAllText(path, "// name: Knife only\r\n// group: Fun\r\nmp_t_default_secondary \"\"\r\n", new System.Text.UTF8Encoding(true));
        ConfigMetadata header = ConfigMetadata.Read(path);
        Assert.Equal("Knife only", header.Name);
        Assert.Equal("Fun", header.Group);
    }
}
