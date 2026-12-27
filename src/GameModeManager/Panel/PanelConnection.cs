// Included libraries
using System.Text;
using System.Diagnostics;
using System.Text.Json;
using System.Net.WebSockets;
using System.Threading.Channels;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Panel
{
    // Define class
    // The link to the web panel: an outgoing WebSocket, so the game host needs no open port. It runs on a background task and
    // never touches CounterStrikeSharp: commands go to the game thread through onCommand (PanelAgent hands them to
    // Server.NextWorldUpdate), and what goes back are finished JSON strings, queued by Send from any thread.
    // It reconnects on its own (1 s, doubling to 60 s, with jitter) and logs only when the link goes up or down, not every retry.
    public sealed class PanelConnection
    {
        // Define class properties
        public const int MaxMessageBytes = 1024 * 1024;   // The panel's limit too: a bigger message ends the link
        private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(15);   // For the connection, then for the panel's welcome
        private static readonly TimeSpan Lasted = TimeSpan.FromSeconds(30);       // A link up for less counts as a failure: the next wait is longer
        private readonly Uri _url;
        private readonly PanelSecrets _secrets;
        private readonly string _hello;
        private readonly Action<PanelCommand> _onCommand;
        private readonly Action _onConnected;
        private readonly ILogger _logger;
        private readonly PanelOutbox _outbox = new();
        private readonly CancellationTokenSource _stop = new();      // Aborts everything
        private readonly CancellationTokenSource _closing = new();   // Stop asked for a clean close
        private readonly ConcurrentDictionary<string, bool> _tooLargeLogged = new();
        private Task? _loop;
        private string? _lastProblem;
        private volatile bool _connected; // Set by the background task, read from the game thread and others

        // Define class constructor
        public PanelConnection(Uri url, PanelSecrets secrets, string hello, Action<PanelCommand> onCommand, Action onConnected, ILogger logger)
        {
            _url = url;
            _secrets = secrets;
            _hello = hello;
            _onCommand = onCommand;
            _onConnected = onConnected;
            _logger = logger;
        }

        public bool Connected => _connected;

        // Define class methods
        public void Start()
        {
            _loop = Task.Run(() => RunAsync(_stop.Token));
        }

        // Closes the link with a close frame, so the panel lets this server go at once and a reloaded GameModeManager's new
        // link isn't taken for a second one. Waits at most a second on the game thread (one round trip to the panel is usual),
        // then aborts whatever is left, so a reload never leaves an old loop running.
        public void Stop()
        {
            _outbox.Complete();   // The writer finishes the message it's on, then sends the close frame
            _closing.Cancel();    // A wait to reconnect, or a connect, ends at once
            try
            {
                _loop?.Wait(TimeSpan.FromSeconds(1));
            }
            catch (AggregateException)
            {
            }
            _stop.Cancel();
        }

        // From any thread. Dropped when not connected: the agent sends a full status on every (re)connect anyway.
        // An event or a chat line: the oldest go when too many wait
        public void Send(string json)
        {
            if (Connected)
                _outbox.Add(json);
        }

        // The answer to a command: never dropped, as the panel is waiting for it
        public void SendResult(string json)
        {
            if (Connected)
                _outbox.AddResult(json);
        }

        // A status: each one is the whole state, so only the newest waits
        public void SendStatus(string json)
        {
            if (Connected)
                _outbox.SetStatus(json);
        }

        // Whether the panel takes a message this long. A UTF-8 character is at most 3 bytes per UTF-16 char, so most are
        // answered without counting.
        public static bool Fits(string json) => json.Length <= MaxMessageBytes / 3 || Encoding.UTF8.GetByteCount(json) <= MaxMessageBytes;

        private async Task RunAsync(CancellationToken stop)
        {
            int failures = 0;
            using var ending = CancellationTokenSource.CreateLinkedTokenSource(stop, _closing.Token);
            while (!ending.IsCancellationRequested)
            {
                bool wasUp = false;
                long upSince = 0;
                TimeSpan wait = TimeSpan.Zero;
                try
                {
                    using var socket = new ClientWebSocket();
                    socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);   // Cloudflare drops idle links after about 100 s
                    // A ping the panel doesn't answer: the link is dead, though nothing closed it (a router or host that dropped it)
                    socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(45);
                    socket.Options.CollectHttpResponseDetails = true;   // The status code, for Refusal
                    socket.Options.SetRequestHeader("Authorization", $"Bearer {_secrets.Token}");
                    if (_secrets.AccessClientId.Length > 0)
                    {
                        socket.Options.SetRequestHeader("CF-Access-Client-Id", _secrets.AccessClientId);
                        socket.Options.SetRequestHeader("CF-Access-Client-Secret", _secrets.AccessClientSecret);
                    }

                    using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(ending.Token))
                    {
                        connectTimeout.CancelAfter(AnswerWait);
                        try
                        {
                            await socket.ConnectAsync(_url, connectTimeout.Token);
                        }
                        catch (WebSocketException error) when (Refusal((int)socket.HttpStatusCode) is string why)
                        {
                            throw new IOException(why, error);
                        }
                    }
                    string? first;
                    using (var answerTimeout = CancellationTokenSource.CreateLinkedTokenSource(ending.Token))
                    {
                        // A proxy can take the connection while the panel behind it never answers
                        answerTimeout.CancelAfter(AnswerWait);
                        await SendTextAsync(socket, _hello, answerTimeout.Token);
                        first = await ReceiveTextAsync(socket, answerTimeout.Token);
                    }
                    string? refused = null;
                    using (JsonDocument answer = JsonDocument.Parse(first ?? "{}"))
                    {
                        string type = TypeOf(answer.RootElement);
                        if (type == "error")
                            refused = answer.RootElement.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                                ? message.GetString() ?? ""
                                : "no reason given";
                        // Closed first (a panel that's stopping), or a message that overtook the welcome: tried again soon
                        else if (type != "welcome")
                            throw new IOException("it ended the link before its welcome");
                    }
                    if (refused != null)
                    {
                        // A protocol or version mismatch won't fix itself in a minute
                        Problem($"The panel refused this server: {PanelProtocol.Plain(refused, 256)}");
                        wait = TimeSpan.FromMinutes(5);
                        throw new InvalidDataException(refused);
                    }

                    // What the last link didn't get to send isn't for this one: the panel failed its commands when it dropped
                    _outbox.Clear();
                    _connected = wasUp = true;
                    upSince = Stopwatch.GetTimestamp();
                    _logger.LogInformation("[Panel] Connected to {Url}", _url.GetLeftPart(UriPartial.Authority));
                    _lastProblem = null;
                    if (!_closing.IsCancellationRequested)
                        _onConnected();

                    // Reading stops only for an abort, not for Stop's close: the panel's answer to the close frame ends it
                    using var linkDown = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    Task writer = WriteLoopAsync(socket, linkDown.Token);
                    try
                    {
                        await ReadLoopAsync(socket, stop);
                    }
                    finally
                    {
                        linkDown.Cancel();
                        await Task.WhenAny(writer, Task.Delay(1000));
                    }
                    if (!ending.IsCancellationRequested && socket.CloseStatus is { } status && status != WebSocketCloseStatus.NormalClosure)
                        Problem($"The panel closed the link: {PanelProtocol.Plain(socket.CloseStatusDescription ?? "no reason given", 256)} ({(int)status})");
                    if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived)
                    {
                        using var closeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", closeTimeout.Token);
                    }
                }
                catch (OperationCanceledException) when (ending.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception error) when (_closing.IsCancellationRequested && error is WebSocketException or IOException)
                {
                    // Stopping: the panel ended the link as it answered the close
                    break;
                }
                catch (Exception error) when (error is WebSocketException or OperationCanceledException or JsonException or InvalidDataException or IOException)
                {
                    // A refusal after the connection was logged above with its reason
                    if (wait == TimeSpan.Zero)
                        Problem($"Can't reach the panel at {_url.GetLeftPart(UriPartial.Authority)}: {(error is OperationCanceledException ? "no answer in time" : error.Message)}");
                }
                catch (Exception error)
                {
                    // Anything else must not end the loop: its task would fault unseen, and this server would be off the panel,
                    // with nothing in the log, until GameModeManager reloads
                    _logger.LogError(error, "[Panel] The link to the panel failed");
                }
                finally
                {
                    _connected = false;
                    if (wasUp)
                        _logger.LogInformation(ending.IsCancellationRequested ? "[Panel] Link to the panel closed" : "[Panel] Link to the panel closed; reconnecting");
                }

                if (wait == TimeSpan.Zero)
                {
                    failures = wasUp && Stopwatch.GetElapsedTime(upSince) > Lasted ? 0 : failures + 1;
                    double seconds = Math.Min(60, Math.Pow(2, Math.Max(0, failures - 1)));
                    wait = TimeSpan.FromSeconds(seconds * (0.8 + Random.Shared.NextDouble() * 0.4));
                }
                try
                {
                    await Task.Delay(wait, ending.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        // What an answer other than a link means, in words the server's owner can act on. Null: the error says it
        internal static string? Refusal(int status) => status switch
        {
            400 => "it refused the address or the link. The panel's AllowedHosts must have the host in Panel.Url, that needs wss://, and the proxy in front of the panel must pass X-Forwarded-Proto (400)",
            401 => "the token in panel-secrets.json is wrong, or was replaced on the panel. Make a new one in Site settings, Servers (401)",
            403 => "Cloudflare Access refused it. Check AccessClientId and AccessClientSecret in panel-secrets.json (403)",
            404 => "there's no panel at this address. Panel.Url ends in /agent (404)",
            429 => "too many tries from this address. The next ones wait longer (429)",
            502 or 503 or 504 or 520 or 521 or 522 or 523 or 524 or 530 => $"the panel isn't running, or the proxy in front of it can't reach it ({status})",
            _ => null
        };

        // The same problem twice in a row is logged once, so a panel that's down doesn't fill the log
        private void Problem(string text)
        {
            if (text != _lastProblem)
                _logger.LogWarning("[Panel] {Problem}", text);
            _lastProblem = text;
        }

        private async Task ReadLoopAsync(ClientWebSocket socket, CancellationToken stop)
        {
            while (!stop.IsCancellationRequested)
            {
                string? text = await ReceiveTextAsync(socket, stop);
                if (text == null)
                    return;

                // While Stop closes the link, nothing more goes to the game thread: the plugin is unloading
                if (_closing.IsCancellationRequested)
                    continue;
                PanelCommand? command = ReadCommand(text, out string? unreadable);
                if (unreadable != null)
                {
                    // A command with an id but fields of the wrong kind: a panel bug, answered so the panel doesn't wait for it
                    _logger.LogWarning("[Panel] A command from the panel couldn't be read, so it was refused");
                    Answer(unreadable, PanelResult.Failed());
                    continue;
                }
                if (command == null)
                    continue;   // Not JSON, not a command (a newer panel's message: ignored, not fatal), or no id to answer
                try
                {
                    _onCommand(command);
                }
                catch (Exception error)
                {
                    _logger.LogError(error, "[Panel] {Command} failed", command.Name);
                    Answer(command.Id, PanelResult.Failed());
                }
            }
        }

        private void Answer(string id, PanelResult result)
        {
            result.Id = id;
            SendResult(JsonSerializer.Serialize(result, PanelProtocol.Json));
        }

        // A command from the panel, or null for anything else. Each field is checked before it's read: "id": null or a number
        // where text belongs would otherwise throw out of the read loop. A command that has an id but can't be read sets
        // unreadable, so it can be answered. Names are made plain here, for the log and for players' chat.
        internal static PanelCommand? ReadCommand(string text, out string? unreadable)
        {
            unreadable = null;
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(text);
            }
            catch (JsonException)
            {
                return null;
            }
            using (document)
            {
                JsonElement root = document.RootElement;
                if (TypeOf(root) != "command")
                    return null;
                string id = root.TryGetProperty("id", out JsonElement idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetString() ?? "" : "";
                if (id.Length is 0 or > 128)
                    return null;

                PanelCommand? command;
                try
                {
                    command = root.Deserialize<PanelCommand>(PanelProtocol.Json);
                }
                catch (JsonException)
                {
                    command = null;
                }
                if (command == null)
                {
                    unreadable = id;
                    return null;
                }
                // The arguments stay as they came: each command checks its own, and refuses a line break rather than losing it
                command.Id = id;
                command.Type ??= "";
                command.Name = PanelProtocol.Plain(command.Name, 64);
                command.AdminSteamId = PanelProtocol.Plain(command.AdminSteamId, 32);
                command.AdminName = PanelProtocol.Plain(command.AdminName, 64);
                command.Args = command.Args?.ToDictionary(arg => arg.Key, arg => arg.Value ?? "") ?? new();
                return command;
            }
        }

        private async Task WriteLoopAsync(ClientWebSocket socket, CancellationToken linkDown)
        {
            try
            {
                while (await _outbox.WaitAsync(linkDown))
                {
                    while (_outbox.TryTake(out string? json))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(json);
                        if (bytes.Length > MaxMessageBytes)
                        {
                            // The panel would end the link for it, and the next status would do the same again
                            string kind = KindOf(json);
                            if (_tooLargeLogged.TryAdd(kind, true))
                                _logger.LogWarning("[Panel] A {Kind} message is over the panel's 1 MB limit ({Bytes} bytes), so it wasn't sent", kind, bytes.Length);
                            continue;
                        }
                        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, linkDown);
                    }
                }
                // Stop: a close frame, not an abort
                using var closeTimeout = CancellationTokenSource.CreateLinkedTokenSource(linkDown);
                closeTimeout.CancelAfter(TimeSpan.FromSeconds(1));
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", closeTimeout.Token);
            }
            catch (Exception error) when (error is OperationCanceledException or WebSocketException or ChannelClosedException or IOException or ObjectDisposedException)
            {
            }
        }

        // The message's type ("status", "result" ...): the serializer writes it first
        private static string KindOf(string json)
        {
            const string start = "{\"type\":\"";
            int end = json.StartsWith(start, StringComparison.Ordinal) ? json.IndexOf('"', start.Length) : -1;
            return end > start.Length && end - start.Length <= 16 ? json[start.Length..end] : "panel";
        }

        private static async Task SendTextAsync(ClientWebSocket socket, string text, CancellationToken stop)
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, stop);
        }

        private static async Task<string?> ReceiveTextAsync(ClientWebSocket socket, CancellationToken stop)
        {
            var buffer = new byte[16 * 1024];
            using var message = new MemoryStream();
            while (true)
            {
                WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, stop);
                if (received.MessageType == WebSocketMessageType.Close)
                    return null;
                message.Write(buffer, 0, received.Count);
                if (message.Length > MaxMessageBytes)
                    throw new InvalidDataException("Message too large.");
                if (received.EndOfMessage)
                    return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }
        }

        private static string TypeOf(JsonElement root) =>
            root.ValueKind == JsonValueKind.Object && root.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String
                ? type.GetString() ?? ""
                : "";
    }

    // Define class
    // What waits to go to the panel, in the order it came, so a result still goes before the status that follows it. Results
    // are never dropped: the panel waits for each. A status is the whole state, so a newer one replaces one still waiting
    // (at the end, after the results before it). Events and chat lines lose the oldest when more than 256 wait.
    // Any thread adds; the link's writer takes.
    internal sealed class PanelOutbox
    {
        // Define class properties
        public const int MaxOthers = 256;
        private enum Kind { Result, Status, Other }
        private readonly object _lock = new();
        private readonly LinkedList<(Kind Kind, string Json)> _waiting = new();
        private LinkedListNode<(Kind Kind, string Json)>? _status;
        private int _others;
        private volatile bool _complete;
        // Rung after each add; it holds one ring, so the writer wakes once for any number of adds
        private readonly Channel<bool> _bell = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

        // Define class methods
        public void AddResult(string json) => Add(Kind.Result, json);

        public void SetStatus(string json) => Add(Kind.Status, json);

        public void Add(string json) => Add(Kind.Other, json);

        private void Add(Kind kind, string json)
        {
            lock (_lock)
            {
                if (_complete)
                    return;
                if (kind == Kind.Status && _status != null)
                    _waiting.Remove(_status);
                if (kind == Kind.Other && _others >= MaxOthers)
                {
                    LinkedListNode<(Kind Kind, string Json)>? oldest = _waiting.First;
                    while (oldest != null && oldest.Value.Kind != Kind.Other)
                        oldest = oldest.Next;
                    if (oldest != null)
                    {
                        _waiting.Remove(oldest);
                        _others--;
                    }
                }
                LinkedListNode<(Kind Kind, string Json)> added = _waiting.AddLast((kind, json));
                if (kind == Kind.Status)
                    _status = added;
                else if (kind == Kind.Other)
                    _others++;
            }
            _bell.Writer.TryWrite(true);
        }

        public bool TryTake([NotNullWhen(true)] out string? json)
        {
            lock (_lock)
            {
                json = null;
                if (_complete || _waiting.First is not { } first)
                    return false;
                _waiting.RemoveFirst();
                if (first == _status)
                    _status = null;
                else if (first.Value.Kind == Kind.Other)
                    _others--;
                json = first.Value.Json;
                return true;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _waiting.Clear();
                _status = null;
                _others = 0;
            }
        }

        // For good: nothing more is added or taken, and WaitAsync says false
        public void Complete()
        {
            lock (_lock)
                _complete = true;
            _bell.Writer.TryComplete();
        }

        // True when something may be waiting; false once Complete is called
        public async ValueTask<bool> WaitAsync(CancellationToken cancel)
        {
            if (_complete || !await _bell.Reader.WaitToReadAsync(cancel))
                return false;
            _bell.Reader.TryRead(out _);
            return !_complete;
        }
    }
}
