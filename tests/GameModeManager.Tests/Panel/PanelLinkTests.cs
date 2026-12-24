using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using CounterStrikeSharp.API.Core.Translations;
using GameModeManager.Common;
using GameModeManager.Panel;
using GameModeManager.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameModeManager.Tests.Panel;

// The link to the panel, through a fake panel on 127.0.0.1 (FakePanel): odd frames don't end it, a command that can't be read
// or that throws is still answered, Panel.Allow's refusals, and the close frame on Stop. Nothing here reaches the game.
public sealed class PanelLinkTests : IDisposable
{
    private const string Hello = """{"type":"hello","protocol":1,"server":"Test","gmmVersion":"0.0.0","cssVersion":"0"}""";
    private readonly FakePanel _panel = new();
    private readonly Channel<PanelCommand> _commands = Channel.CreateUnbounded<PanelCommand>();
    private readonly List<PanelConnection> _connections = new();

    // The panel first: with its links gone each Stop returns at once instead of waiting for an answer to its close
    public void Dispose()
    {
        _panel.Dispose();
        _connections.ForEach(connection => connection.Stop());
    }

    private PanelConnection Connect(Action<PanelCommand>? onCommand = null)
    {
        var connection = new PanelConnection(_panel.Url, new PanelSecrets { Token = "test-token" }, Hello,
            onCommand ?? (command => _commands.Writer.TryWrite(command)), () => { }, NullLogger.Instance);
        _connections.Add(connection);
        connection.Start();
        return connection;
    }

    // Up once the agent has had the welcome: Connected is set just after it reads it
    private static async Task UpAsync(PanelConnection connection)
    {
        var waited = Stopwatch.StartNew();
        while (!connection.Connected)
        {
            Assert.True(waited.Elapsed < FakePanel.Wait, "The agent never took the welcome.");
            await Task.Delay(10);
        }
    }

    private async Task<PanelCommand> NextCommandAsync()
    {
        using var timeout = new CancellationTokenSource(FakePanel.Wait);
        return await _commands.Reader.ReadAsync(timeout.Token);
    }

    [Fact]
    public async Task SendsTheTokenAndHello()
    {
        Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        Assert.Contains("Authorization: Bearer test-token", link.Request);
        JsonElement hello = await link.ReceiveAsync("hello");
        Assert.Equal(1, hello.GetProperty("protocol").GetInt32());
    }

    // Each of these threw out of the read loop (or ended the link) before: the task faulted unseen and the server stayed off
    // the panel until GameModeManager reloaded
    [Fact]
    public async Task OddFramesLeaveTheLinkUp()
    {
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        foreach (string odd in new[]
        {
            """{"type":5}""",
            """{"type":null,"id":"x"}""",
            """[1,2,3]""",
            "\"command\"",
            "not JSON at all",
            "",
            """{"type":"command","id":null,"name":"change_map"}""",
            """{"type":"command","id":7,"name":"change_map"}""",
            """{"type":"command","name":"change_map"}""",
            """{"type":"something-newer","id":"y"}""",
            $$"""{"type":"command","id":"{{new string('i', 200)}}","name":"change_map"}"""
        })
            await link.SendAsync(odd);
        await link.SendAsync("""{"type":"command","id":"ok","name":"change_map","args":{"map":"de_dust2"},"adminSteamId":"76561198000000000","adminName":"Nick"}""");

        PanelCommand command = await NextCommandAsync();
        Assert.Equal("ok", command.Id);
        Assert.Equal("de_dust2", command.Arg("map"));
        Assert.True(connection.Connected);
        Assert.Equal(1, _panel.Accepted);   // No reconnect
        Assert.False(_commands.Reader.TryRead(out _));
    }

    // A command with an id but a field of the wrong kind is answered at once, not left for the panel's 15 s timeout
    [Theory]
    [InlineData("""{"type":"command","id":"bad","name":"change_map","args":{"map":1}}""")]
    [InlineData("""{"type":"command","id":"bad","name":5}""")]
    [InlineData("""{"type":"command","id":"bad","name":"kick","args":["a"]}""")]
    public async Task AnswersACommandItCantRead(string frame)
    {
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        await link.SendAsync(frame);
        JsonElement result = await link.ReceiveAsync("result");
        Assert.Equal("bad", result.GetProperty("id").GetString());
        Assert.False(result.GetProperty("ok").GetBoolean());
        Assert.Equal(PanelResult.Failed().Message, result.GetProperty("message").GetString());
        Assert.False(_commands.Reader.TryRead(out _));
    }

    // The agent's own handler throwing (here, as if Server.NextFrame did) is answered too, and the link stays up
    [Fact]
    public async Task AnswersACommandItsHandlerThrewOn()
    {
        int calls = 0;
        PanelConnection connection = Connect(command =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                throw new InvalidOperationException("test");
            _commands.Writer.TryWrite(command);
        });
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        await link.SendAsync("""{"type":"command","id":"first","name":"change_map"}""");
        JsonElement result = await link.ReceiveAsync("result");
        Assert.Equal("first", result.GetProperty("id").GetString());
        Assert.False(result.GetProperty("ok").GetBoolean());

        await link.SendAsync("""{"type":"command","id":"second","name":"change_map"}""");
        Assert.Equal("second", (await NextCommandAsync()).Id);
        Assert.Equal(1, _panel.Accepted);
    }

    // An error with a message that isn't text is still read as a refusal (it threw before)
    [Fact]
    public async Task ReadsARefusalWithAnOddMessage()
    {
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.ReceiveAsync("hello");
        await link.SendAsync("""{"type":"error","message":42}""");
        await Task.Delay(200);
        Assert.False(connection.Connected);
        Assert.Equal(1, _panel.Accepted);   // A refusal waits 5 minutes before trying again
    }

    // Stop sends a close frame (it aborted before), so the panel lets the server go at once, and returns within its second
    [Fact]
    public async Task StopClosesTheLink()
    {
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        Task<string?> closing = link.ReceiveAsync();
        var took = Stopwatch.StartNew();
        await Task.Run(connection.Stop);
        took.Stop();

        Assert.Null(await closing);
        Assert.Equal(WebSocketCloseStatus.NormalClosure, link.Socket.CloseStatus);
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(3), $"Stop took {took.Elapsed.TotalMilliseconds:0} ms");
        Assert.False(connection.Connected);
    }

    // A result over the panel's 1 MB limit would end the link: a short refusal goes in its place
    [Fact]
    public async Task ResultsOverTheLimitAreReplaced()
    {
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        connection.SendResult(PanelAgent.ResultJson(new PanelResult { Id = "big", Ok = true, Output = new string('x', PanelConnection.MaxMessageBytes) }));
        JsonElement result = await link.ReceiveAsync("result");
        Assert.Equal("big", result.GetProperty("id").GetString());
        Assert.False(result.GetProperty("ok").GetBoolean());
        Assert.True(connection.Connected);
    }

    // Drain answers a command that threw on the game thread: the panel says it failed (it may have half run), not that it
    // timed out after 15 s. The agent is made without its game parts, so the command throws as soon as it runs.
    [Fact]
    public async Task DrainAnswersACommandThatThrew()
    {
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        var agent = new PanelAgent(null!, null!, null!, null!, null!, NullLogger<PanelAgent>.Instance);
        Hidden.SetField(agent, "_connection", connection);
        Hidden.Field<ConcurrentQueue<PanelCommand>>(agent, "_waiting").Enqueue(new PanelCommand { Id = "threw", Name = "change_map" });
        Hidden.Call(agent, "Drain");

        JsonElement result = await link.ReceiveAsync("result");
        Assert.Equal("threw", result.GetProperty("id").GetString());
        Assert.False(result.GetProperty("ok").GetBoolean());
        Assert.Equal(PanelResult.Failed().Message, result.GetProperty("message").GetString());
    }

    // Panel.Allow: a command outside it is refused at once, in the server's language, and never queued for the game thread
    [Fact]
    public async Task RefusesWhatPanelAllowLeavesOut()
    {
        using var scope = new CultureScope("en-US");
        PanelConnection connection = Connect();
        FakePanel.Link link = await _panel.NextLinkAsync();
        await link.WelcomeAsync();
        await UpAsync(connection);

        var agent = new PanelAgent(null!, null!, null!, null!, new StringLocalizer(new JsonStringLocalizer(LangFolder())), NullLogger<PanelAgent>.Instance);
        agent.OnConfigParsed(new Config { Panel = new PanelSettings { Allow = new() { "maps", "settings" } } });
        Hidden.SetField(agent, "_connection", connection);
        Hidden.Call(agent, "OnCommand", new PanelCommand { Id = "no", Name = "plugin", Args = new() { ["action"] = "unload", ["plugin"] = "Other" } });

        JsonElement result = await link.ReceiveAsync("result");
        Assert.Equal("no", result.GetProperty("id").GetString());
        Assert.False(result.GetProperty("ok").GetBoolean());
        Assert.Equal("This server's Panel.Allow leaves out plugins.", result.GetProperty("message").GetString());
        Assert.True(Hidden.Field<ConcurrentQueue<PanelCommand>>(agent, "_waiting").IsEmpty);
    }

    private static string LangFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "GameModeManager.sln")))
                return Path.Combine(folder.FullName, "src", "GameModeManager", "lang");
        throw new DirectoryNotFoundException("GameModeManager.sln isn't above " + AppContext.BaseDirectory);
    }
}
