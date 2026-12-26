using System.Text.Json.Nodes;
using GameModeManager.Integrations.GG1MapChooser;
using GameModeManager.Maps;
using GameModeManager.Modes;
using GameModeManager.Shared.Models;

namespace GameModeManager.Tests.Integrations;

// GGMCmaps.tuning.json: one GG1MapChooser pool per mode, rebuilt from the modes' map groups, keeping what was tuned by hand
public class MapPoolsTests
{
    private static IMode Mode(string name, params IMap[] maps) =>
        new Mode(name, name.ToLowerInvariant() + ".cfg", new HashSet<IMapGroup> { new MapGroup("mg_" + name.ToLowerInvariant(), maps.ToHashSet()) });

    private static JsonObject Existing(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void BuildsOnePoolPerModeInNameOrder()
    {
        JsonObject pools = MapPools.Build(new[]
        {
            Mode("Wingman", new Map("de_vertigo", "Vertigo")),
            Mode("arena", new Map("am_aim", "Aim")),
            Mode("Casual", new Map("de_mirage", "Mirage"), new Map("de_dust2", "Dust II"), new Map("Cs_Office", "Office"))
        }, null);

        Assert.Equal(new[] { "arena", "Casual", "Wingman" }, pools.Select(p => p.Key));
        Assert.Equal(new[] { "Cs_Office", "de_dust2", "de_mirage" }, pools["Casual"]!.AsObject().Select(m => m.Key));
    }

    [Fact]
    public void LeavesOutModesWithoutMaps()
    {
        // GG1MapChooser refuses an empty pool
        JsonObject pools = MapPools.Build(new[] { Mode("Empty"), Mode("Casual", new Map("de_dust2")) }, null);
        Assert.Equal(new[] { "Casual" }, pools.Select(p => p.Key));
    }

    [Fact]
    public void DescribesWorkshopAndGameMaps()
    {
        JsonObject pools = MapPools.Build(new[] { Mode("Casual", new Map("de_dust2", "Dust II"), new Map("awp_lego", 3070290240, "Lego")) }, null);
        Assert.Equal("""{"ws":false,"display":"Dust II","mapid":"","minplayers":0,"maxplayers":0,"weight":1}""", pools["Casual"]!["de_dust2"]!.ToJsonString());
        Assert.Equal("""{"ws":true,"display":"Lego","mapid":"3070290240","minplayers":0,"maxplayers":0,"weight":1}""", pools["Casual"]!["awp_lego"]!.ToJsonString());
    }

    [Fact]
    public void KeepsWhatWasTunedByHand()
    {
        JsonObject existing = Existing("""
            {
              "Casual": {
                "de_dust2": { "ws": false, "display": "Old name", "mapid": "", "minplayers": 4, "maxplayers": 20, "weight": 3 },
                "de_removed": { "weight": 9 }
              },
              "Old mode": { "de_dust2": { "weight": 5 } }
            }
            """);
        JsonObject pools = MapPools.Build(new[] { Mode("Casual", new Map("de_dust2", "Dust II"), new Map("de_mirage", "Mirage")) }, existing);

        // The limits and weight stay; the name and workshop details are the mode's own. Maps and modes that are gone go.
        Assert.Equal("""{"ws":false,"display":"Dust II","mapid":"","minplayers":4,"maxplayers":20,"weight":3}""", pools["Casual"]!["de_dust2"]!.ToJsonString());
        Assert.Equal(1, (int)pools["Casual"]!["de_mirage"]!["weight"]!);
        Assert.Equal(new[] { "de_dust2", "de_mirage" }, pools["Casual"]!.AsObject().Select(m => m.Key));
        Assert.Equal(new[] { "Casual" }, pools.Select(p => p.Key));
    }

    // A hand-edited value that isn't a whole number falls back to the default
    [Theory]
    [InlineData("\"3\"")]
    [InlineData("2.5")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("[3]")]
    [InlineData("{ \"value\": 3 }")]
    [InlineData("99999999999")]
    public void FallsBackWhenATunedValueIsntANumber(string weight)
    {
        JsonObject existing = Existing($$"""{ "Casual": { "de_dust2": { "weight": {{weight}}, "minplayers": 2 } } }""");
        JsonObject pools = MapPools.Build(new[] { Mode("Casual", new Map("de_dust2")) }, existing);
        Assert.Equal(1, (int)pools["Casual"]!["de_dust2"]!["weight"]!);
        Assert.Equal(2, (int)pools["Casual"]!["de_dust2"]!["minplayers"]!);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("\"tuned\"")]
    [InlineData("[]")]
    [InlineData("null")]
    public void IgnoresAMapEntryThatIsntAnObject(string entry)
    {
        JsonObject existing = Existing($$"""{ "Casual": { "de_dust2": {{entry}} } }""");
        JsonObject pools = MapPools.Build(new[] { Mode("Casual", new Map("de_dust2")) }, existing);
        Assert.Equal(1, (int)pools["Casual"]!["de_dust2"]!["weight"]!);
    }

    // A map lost to a typo in the map group file took its weight with it: the file is copied first when that's about to happen
    [Fact]
    public void NamesTheTunedMapsThatWouldGo()
    {
        JsonObject existing = Existing("""
            { "Casual": { "de_dust2": { "weight": 3 }, "de_nuke": { "weight": 1, "minplayers": 0, "maxplayers": 0 }, "de_train": { "maxplayers": 10 }, "odd": 5 },
              "Retired": { "de_cache": { "minplayers": 4 } }, "Odd": 5 }
            """);
        JsonObject pools = MapPools.Build(new[] { Mode("Casual", new Map("de_dust2")) }, existing);
        Assert.Equal(new[] { "Casual: de_train", "Retired: de_cache" }, MapPools.Lost(existing, pools));
        Assert.Empty(MapPools.Lost(pools, pools));
    }

    // A line copied and not renamed: "an item with the same key" stopped the pools and everything after them
    [Theory]
    [InlineData("""{ "Casual": { "de_dust2": { "weight": 3 }, "de_dust2": { "weight": 1 } } }""")]
    [InlineData("""{ "Casual": {}, "Casual": {} }""")]
    public void AMapListedTwiceIsABrokenFile(string json)
    {
        string file = Path.Combine(Path.GetTempPath(), $"gmm-pools-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(file, json);
            Assert.Null(MapPools.ReadJson(file, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, out bool broken));
            Assert.True(broken);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // JsonNode's string indexer throws on an array or a value: one mode entry that isn't an object once stopped every pool being
    // built, and GG1MapChooser got no maps from GameModeManager at all
    [Theory]
    [InlineData("[]")]
    [InlineData("\"Casual\"")]
    [InlineData("5")]
    public void IgnoresAModeEntryThatIsntAnObject(string entry)
    {
        JsonObject existing = Existing($$"""{ "Casual": {{entry}} }""");
        JsonObject pools = MapPools.Build(new[] { Mode("Casual", new Map("de_dust2")) }, existing);
        Assert.Equal(1, (int)pools["Casual"]!["de_dust2"]!["weight"]!);
    }
}
