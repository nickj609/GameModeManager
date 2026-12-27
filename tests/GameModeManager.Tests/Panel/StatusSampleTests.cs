using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameModeManager.Panel;

namespace GameModeManager.Tests.Panel;

// The status both programs agree on: status.json here is a copy of the panel's docs/samples/status.json, which its stand-in
// server sends and its tests read. A field renamed or added on one side only fails here, where the panel would show nothing.
// Changing the status means changing both copies, the panel's Protocol/Messages.cs and its Agent-Protocol page.
public sealed class StatusSampleTests
{
    private static readonly string Copy = Path.Combine(AppContext.BaseDirectory, "Panel", "status.json");

    // Nothing in the sample is a name this side doesn't send
    [Fact]
    public void EveryNameInTheSampleIsOneOfOurs()
    {
        var strict = new JsonSerializerOptions(PanelProtocol.Json) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        Assert.NotNull(Sample(Copy).Deserialize<PanelStatus>(strict));
    }

    // And everything this side sends is in it
    [Fact]
    public void EverythingWeSendIsInTheSample()
    {
        var missing = new List<string>();
        Compare(typeof(PanelStatus), new[] { Sample(Copy) }, "status", missing);
        Assert.True(missing.Count == 0, "Not in the sample: " + string.Join(", ", missing));
    }

    // With the panel's repository beside this one, as on the author's PC, the two copies are the same. CI has only this one
    [Fact]
    public void TheCopyIsThePanels()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "GameModeManager.sln")))
            folder = folder.Parent;
        string panel = Path.Combine(folder!.Parent!.FullName, "GameModeManager-WebPanel", "docs", "samples", "status.json");
        if (File.Exists(panel))
            Assert.True(File.ReadAllText(panel).ReplaceLineEndings() == File.ReadAllText(Copy).ReplaceLineEndings(), $"Copy {panel} over tests/GameModeManager.Tests/Panel/status.json");
    }

    private static JsonElement Sample(string path) => JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("status");

    // Each property of the type is in one of the sample's objects of that kind, all the way down. A dictionary's keys are data
    private static void Compare(Type type, IReadOnlyCollection<JsonElement> samples, string path, List<string> missing)
    {
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            List<JsonElement> values = samples.Where(sample => sample.TryGetProperty(name, out _)).Select(sample => sample.GetProperty(name)).ToList();
            if (values.Count == 0)
            {
                missing.Add($"{path}.{name}");
                continue;
            }

            Type inner = property.PropertyType;
            if (inner.IsGenericType && inner.GetGenericTypeDefinition() == typeof(List<>))
            {
                inner = inner.GetGenericArguments()[0];
                values = values.Where(value => value.ValueKind == JsonValueKind.Array).SelectMany(value => value.EnumerateArray()).ToList();
            }
            if (inner.Assembly == typeof(PanelStatus).Assembly && !typeof(IDictionary).IsAssignableFrom(inner))
                Compare(inner, values.Where(value => value.ValueKind == JsonValueKind.Object).ToList(), $"{path}.{name}", missing);
        }
    }
}
