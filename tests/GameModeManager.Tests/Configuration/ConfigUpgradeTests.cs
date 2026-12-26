using System.Text.Json;
using System.Text.Json.Nodes;
using GameModeManager.Configuration;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Configuration;

// How an older GameModeManager.json gets the settings added since: every missing one with its default, section by section,
// and nothing the owner set is changed
public class ConfigUpgradeTests
{
    private static List<string> Merge(JsonObject file, JsonObject current)
    {
        var added = new List<string>();
        Hidden.Call(typeof(ConfigUpgrade), "Merge", file, current, "", added);
        return added;
    }

    private static JsonObject Json(string text) => (JsonObject)JsonNode.Parse(text)!;

    [Fact]
    public void AddsMissingSettingsWithTheirDotPaths()
    {
        JsonObject file = Json("""{ "Version": 18, "Votes": { "Enabled": true } }""");
        JsonObject current = Json("""{ "Version": 19, "Votes": { "Enabled": false, "Native": { "Questions": true, "Time": 20 } }, "Panel": { "Console": false } }""");

        Assert.Equal(new[] { "Votes.Native", "Panel" }, Merge(file, current));
        Assert.Equal("""{"Version":18,"Votes":{"Enabled":true,"Native":{"Questions":true,"Time":20}},"Panel":{"Console":false}}""", file.ToJsonString());
    }

    [Fact]
    public void AddsTheMissingSettingsOfASectionThatIsThere()
    {
        JsonObject file = Json("""{ "Votes": { "Native": { "Questions": false } } }""");
        Assert.Equal(new[] { "Votes.Native.Time" }, Merge(file, Json("""{ "Votes": { "Native": { "Questions": true, "Time": 20 } } }""")));
        Assert.Equal("""{"Votes":{"Native":{"Questions":false,"Time":20}}}""", file.ToJsonString());
    }

    // Lists are the owner's: a default list never adds or replaces entries
    [Fact]
    public void LeavesListsAsTheyAre()
    {
        JsonObject file = Json("""{ "GameModes": { "List": [ { "Name": "Mine" } ] }, "Tags": [] }""");
        Assert.Empty(Merge(file, Json("""{ "GameModes": { "List": [ { "Name": "Casual" }, { "Name": "Arena" } ] }, "Tags": [ "a" ] }""")));
        Assert.Equal("""{"GameModes":{"List":[{"Name":"Mine"}]},"Tags":[]}""", file.ToJsonString());
    }

    [Fact]
    public void NeverChangesAValueThatIsThere()
    {
        // Even one of another type, or a section the owner turned into a value
        JsonObject file = Json("""{ "Rotation": "off", "Time": null, "Delay": "5" }""");
        Assert.Empty(Merge(file, Json("""{ "Rotation": { "Enabled": true }, "Time": 20, "Delay": 5 }""")));
        Assert.Equal("""{"Rotation":"off","Time":null,"Delay":"5"}""", file.ToJsonString());
    }

    [Fact]
    public void KeepsSettingsItDoesntKnow()
    {
        JsonObject file = Json("""{ "Old": 1, "Votes": { "Retired": true } }""");
        Assert.Equal(new[] { "New" }, Merge(file, Json("""{ "Votes": { }, "New": 2 }""")));
        Assert.Equal("""{"Old":1,"Votes":{"Retired":true},"New":2}""", file.ToJsonString());
    }

    // Names are matched as CounterStrikeSharp reads the file, case and all
    [Fact]
    public void MatchesNamesExactly()
    {
        JsonObject file = Json("""{ "votes": { "enabled": true } }""");
        Assert.Equal(new[] { "Votes" }, Merge(file, Json("""{ "Votes": { "Enabled": true } }""")));
    }

    // The added settings are copies: the defaults' own nodes can't have two parents
    [Fact]
    public void AddsCopiesOfTheDefaults()
    {
        JsonObject current = Json("""{ "Panel": { "Console": false } }""");
        JsonObject file = Json("{}");
        Merge(file, current);
        Assert.NotSame(current["Panel"], file["Panel"]);
        file["Panel"]!["Console"] = true;
        Assert.False((bool)current["Panel"]!["Console"]!);
    }

    // A misspelled name was kept and ignored without a word, and its setting stayed at the default
    [Theory]
    [InlineData("""{ "Votes": { "Enabeld": true } }""", "Votes.Enabeld (Enabled?)")]
    [InlineData("""{ "votes": { } }""", "votes (Votes?)")]
    [InlineData("""{ "Votes": { "Enabled": true, "Colour": "red" } }""", "Votes.Colour")]
    [InlineData("""{ "GameModes": { "List": [ { "Name": "Casual" }, { "Name": "Surf", "Mapgroups": [ "mg_surf" ] } ] } }""", "GameModes.List[1].Mapgroups (MapGroups?)")]
    [InlineData("""{ "$schema": "x", "ConfigVersion": 19, "Votes": 5, "GameModes": { "List": [ 5 ] } }""", null)]
    public void NamesSettingsThatDontExist(string file, string? unknown)
    {
        var config = new Config();
        config.GameModes.List = new() { new ModeEntry(), new ModeEntry() };
        Assert.Equal(unknown == null ? Array.Empty<string>() : new[] { unknown }, ConfigUpgrade.Unknown(Json(file), JsonSerializer.SerializeToNode(config)));
    }

    [Fact]
    public void TheDefaultConfigHasNoUnknownNames()
    {
        JsonNode config = JsonSerializer.SerializeToNode(new Config())!;
        Assert.Empty(ConfigUpgrade.Unknown(config, config));
    }

    // The second time a version's file changed, the first copy stayed and the log named it as the previous file
    [Fact]
    public void KeepsEveryDifferentFileAsACopy()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gmm-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "GameModeManager.json");
            File.WriteAllText(path, "one");
            Assert.Equal(path + ".v19.bak", ConfigUpgrade.Backup(path, 19));
            Assert.Equal(path + ".v19.bak", ConfigUpgrade.Backup(path, 19));   // The same file: one copy
            File.WriteAllText(path, "two");
            Assert.Equal(path + ".v19.2.bak", ConfigUpgrade.Backup(path, 19));
            Assert.Equal("one", File.ReadAllText(path + ".v19.bak"));
            Assert.Equal("two", File.ReadAllText(path + ".v19.2.bak"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // The real config: an empty file gets every section, and a full one nothing
    [Fact]
    public void UpgradesAnEmptyFileToTheWholeConfig()
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        JsonObject current = (JsonObject)JsonSerializer.SerializeToNode(new Config(), options)!;
        JsonObject file = Json("{}");
        Assert.Equal(current.Select(p => p.Key), Merge(file, current));
        Assert.Equal(current.ToJsonString(), file.ToJsonString());
        Assert.Empty(Merge(file, (JsonObject)JsonSerializer.SerializeToNode(new Config(), options)!));
    }
}
