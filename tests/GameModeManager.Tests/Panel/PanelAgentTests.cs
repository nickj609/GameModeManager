using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Panel;

// The agent's parts that need no socket: reading a command, the send queue, Panel.Allow, plain names and the countries URL
public class PanelAgentTests
{
    private static PanelCommand? Read(string text, out string? unreadable) => PanelConnection.ReadCommand(text, out unreadable);

    [Theory]
    [InlineData("""{"type":5,"id":"a"}""")]
    [InlineData("""{"type":"command","id":null,"name":"change_map"}""")]
    [InlineData("""{"type":"command","id":3}""")]
    [InlineData("""{"type":"command"}""")]
    [InlineData("""{"type":"event","id":"a"}""")]
    [InlineData("""[{"type":"command","id":"a"}]""")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("")]
    public void IgnoresWhatIsntACommandWithAnId(string text)
    {
        Assert.Null(Read(text, out string? unreadable));
        Assert.Null(unreadable);
    }

    [Theory]
    [InlineData("""{"type":"command","id":"a","name":5}""")]
    [InlineData("""{"type":"command","id":"a","args":{"map":1}}""")]
    [InlineData("""{"type":"command","id":"a","args":"map"}""")]
    [InlineData("""{"type":"command","id":"a","adminSteamId":76561198000000000}""")]
    public void FlagsACommandItCantRead(string text)
    {
        Assert.Null(Read(text, out string? unreadable));
        Assert.Equal("a", unreadable);
    }

    [Fact]
    public void FillsInMissingAndNullFields()
    {
        PanelCommand command = Read("""{"type":"command","id":"a","name":null,"args":{"map":null},"adminSteamId":null,"adminName":null}""", out _)!;
        Assert.Equal("", command.Name);
        Assert.Equal("", command.Arg("map"));
        Assert.Equal("", command.AdminSteamId);
        Assert.Equal("", command.AdminName);

        command = Read("""{"type":"command","id":"b","args":null}""", out _)!;
        Assert.Empty(command.Args);
        Assert.Equal("", command.Arg("anything"));
    }

    // The admin's name goes into the log and players' chat ("Nick changed the map"): a colour code or line break there
    // would fake another line
    [Fact]
    public void MakesTheAdminsNamePlain()
    {
        PanelCommand command = Read("""{"type":"command","id":"a","name":"change_map","adminName":"  Ni\u0002ck\n[Panel] Owner\u202E  "}""", out _)!;
        Assert.Equal("Nick[Panel] Owner", command.AdminName);
        Assert.Equal(64, Read($$"""{"type":"command","id":"a","adminName":"{{new string('n', 300)}}"}""", out _)!.AdminName.Length);
    }

    [Theory]
    [InlineData("Player", "Player")]
    [InlineData(" \u0004Red\u0001 name\r\n", "Red name")]
    [InlineData("a\u202Eevil\u2066\u2069", "aevil")]
    [InlineData("Émile 日本 🙂", "Émile 日本 🙂")]
    [InlineData("\u0007\u0008", "")]
    [InlineData(null, "")]
    public void PlainNames(string? name, string plain) => Assert.Equal(plain, PanelProtocol.Plain(name, 128));

    [Fact]
    public void PlainNamesAreCutWithoutHalfAnEmoji() => Assert.Equal("ab", PanelProtocol.Plain("ab🙂", 3));

    // Thai, Persian and Saudi Arabic servers format dates in another calendar: the URL went to a year that isn't there
    [Theory]
    [InlineData("th-TH")]
    [InlineData("fa-IR")]
    [InlineData("ar-SA")]
    [InlineData("en-US")]
    [InlineData("")]
    public void CountriesUrlIsTheSameInEveryCulture(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("https://download.db-ip.com/free/dbip-country-lite-2026-12.mmdb.gz", PanelCountries.DownloadUrl(new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc)));
    }

    // The send queue
    private static List<string> Drain(PanelOutbox outbox)
    {
        var sent = new List<string>();
        while (outbox.TryTake(out string? json))
            sent.Add(json);
        return sent;
    }

    [Fact]
    public void KeepsTheOrderAndOnlyTheNewestStatus()
    {
        var outbox = new PanelOutbox();
        outbox.SetStatus("status 1");
        outbox.Add("event 1");
        outbox.AddResult("result 1");
        outbox.SetStatus("status 2");
        outbox.Add("event 2");
        // The result still goes before the status that follows it; the older status went
        Assert.Equal(new[] { "event 1", "result 1", "status 2", "event 2" }, Drain(outbox));
    }

    [Fact]
    public void NeverDropsResults()
    {
        var outbox = new PanelOutbox();
        for (int i = 0; i < 400; i++)
        {
            outbox.Add($"chat {i}");
            if (i % 4 == 0)
                outbox.AddResult($"result {i}");
        }
        List<string> sent = Drain(outbox);
        Assert.Equal(100, sent.Count(json => json.StartsWith("result")));
        Assert.Equal(PanelOutbox.MaxOthers, sent.Count(json => json.StartsWith("chat")));
        Assert.Equal("chat 399", sent[^1]);   // The oldest chat lines went
        Assert.DoesNotContain("chat 0", sent);
    }

    [Fact]
    public void ClearsForANewLink()
    {
        var outbox = new PanelOutbox();
        outbox.AddResult("old result");
        outbox.SetStatus("old status");
        outbox.Add("old event");
        outbox.Clear();
        Assert.Empty(Drain(outbox));
        outbox.SetStatus("new status");
        Assert.Equal(new[] { "new status" }, Drain(outbox));
    }

    [Fact]
    public async Task WakesTheWriterAndEndsWhenComplete()
    {
        var outbox = new PanelOutbox();
        using var timeout = new CancellationTokenSource(FakePanel.Wait);
        ValueTask<bool> waiting = outbox.WaitAsync(timeout.Token);
        outbox.Add("event");
        Assert.True(await waiting);
        Assert.Equal(new[] { "event" }, Drain(outbox));

        outbox.Add("left over");
        outbox.Complete();
        Assert.False(await outbox.WaitAsync(timeout.Token));
        Assert.False(outbox.TryTake(out _));   // Nothing more goes out once Stop has asked for the close
        outbox.AddResult("too late");
        Assert.False(outbox.TryTake(out _));
    }

    [Fact]
    public void FitsChecksBytesNotCharacters()
    {
        Assert.True(PanelConnection.Fits(new string('x', PanelConnection.MaxMessageBytes)));
        Assert.False(PanelConnection.Fits(new string('x', PanelConnection.MaxMessageBytes + 1)));
        Assert.False(PanelConnection.Fits(new string('日', PanelConnection.MaxMessageBytes / 3 + 1)));   // 3 bytes each
    }

    // Panel.Allow
    [Fact]
    public void AllowsEverythingByDefault()
    {
        PanelAllow allow = PanelAllow.From(new Config().Panel.Allow, out List<string> unknown);
        Assert.True(allow.AllowsEverything);
        Assert.Empty(unknown);
        foreach (string command in PanelAllow.Groups.Values.SelectMany(commands => commands))
            Assert.True(allow.Allows(command));
        Assert.True(PanelAllow.From(null, out _).AllowsEverything);
        Assert.True(PanelAllow.From(new[] { "maps", " ALL " }, out _).AllowsEverything);
    }

    [Fact]
    public void AllowsOnlyTheGroupsListed()
    {
        PanelAllow allow = PanelAllow.From(new[] { "Maps", "settings, rounds", "", "consol" }, out List<string> unknown);
        Assert.False(allow.AllowsEverything);
        Assert.Equal(new[] { "consol" }, unknown);
        Assert.Equal(new[] { "maps", "settings", "rounds" }, allow.AllowedGroups);
        Assert.True(allow.Allows("change_map"));
        Assert.True(allow.Allows("start_vote"));
        Assert.True(allow.Allows("set_value"));
        Assert.True(allow.Allows("end_round"));
        Assert.False(allow.Allows("plugin"));
        Assert.False(allow.Allows("console"));
        Assert.False(allow.Allows("moderate"));
        Assert.False(allow.Allows("query"));
        Assert.False(allow.Allows("skin_set"));
        Assert.False(allow.Allows("store_do"));
    }

    // whois (the panel's roles) always runs; any other name in no group is refused while the list is limited
    [Fact]
    public void AlwaysAllowsOnlyWhois()
    {
        PanelAllow none = PanelAllow.From(Array.Empty<string>(), out _);
        Assert.Empty(none.AllowedGroups);
        Assert.True(none.Allows("whois"));
        Assert.False(none.Allows("some_newer_command"));
        Assert.False(none.Allows("change_mode"));
        Assert.True(PanelAllow.Everything.Allows("some_newer_command"));   // Refused by name later, as before
    }

    // The hello says what Panel.Allow takes, so the panel turns off the rest: "all", the groups in their order, or none
    [Fact]
    public void TheHelloSaysWhatPanelAllowTakes()
    {
        static string[] Sent(params string[] allow)
        {
            using var hello = System.Text.Json.JsonDocument.Parse(PanelHello.Json("Test", "2.7.0", "1.0.379", PanelAllow.From(allow, out _)));
            System.Text.Json.JsonElement root = hello.RootElement;
            Assert.Equal("hello", root.GetProperty("type").GetString());
            Assert.Equal(PanelProtocol.Version, root.GetProperty("protocol").GetInt32());
            Assert.Equal("2.7.0", root.GetProperty("gmmVersion").GetString());
            return root.GetProperty("allow").EnumerateArray().Select(group => group.GetString()!).ToArray();
        }

        Assert.Equal(new[] { "all" }, Sent("all"));
        Assert.Equal(new[] { "all" }, Sent(new Config().Panel.Allow.ToArray()));
        Assert.Equal(new[] { "maps", "warmup", "console" }, Sent("console", "Warmup", "maps", "nonsense"));
        Assert.Empty(Sent());
    }

    // Every command PanelCommands, PanelAgent and PanelData handle is in a group, so none slips past Panel.Allow
    [Fact]
    public void EveryCommandIsInAGroup()
    {
        string folder = Path.GetDirectoryName(typeof(PanelAgentTests).Assembly.Location)!;
        for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
        {
            string panel = Path.Combine(dir.FullName, "src", "GameModeManager", "Panel");
            if (!Directory.Exists(panel))
                continue;
            var named = new HashSet<string>();
            string commands = File.ReadAllText(Path.Combine(panel, "PanelCommands.cs"));
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(commands, "\"([a-z_]+)\"(?: or \"([a-z_]+)\")? =>"))
            {
                named.Add(match.Groups[1].Value);
                if (match.Groups[2].Success)
                    named.Add(match.Groups[2].Value);
            }
            named.UnionWith(new[] { "console", "query", "skins", "skin_set", "store", "store_do" });   // PanelAgent.Handle's own
            named.ExceptWith(new[] { "ct", "t", "maps", "modes", "countSkipped", "whenEmpty", "rtv", "interval", "emptyMinutes", "modeVote" });   // Arguments in the same file
            Assert.Contains("change_map", named);
            Assert.DoesNotContain(named, command => PanelAllow.GroupOf(command) == null);
            return;
        }
        throw new DirectoryNotFoundException("src/GameModeManager/Panel isn't above the tests");
    }
}
