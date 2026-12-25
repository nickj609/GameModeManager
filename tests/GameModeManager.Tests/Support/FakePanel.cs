using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace GameModeManager.Tests.Support;

// The web panel's end of the agent link, for tests: a WebSocket server on 127.0.0.1 made from a plain TCP listener (an
// HttpListener needs rights on Windows), so PanelConnection's own ClientWebSocket talks to it as to the panel. Each link
// the agent opens is a Link: the test reads what the agent sent and sends what the panel would.
public sealed class FakePanel : IDisposable
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);   // Long enough for a slow CI machine, short enough to fail
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Channel<Link> _links = Channel.CreateUnbounded<Link>();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Link> _all = new();
    private int _accepted;

    // Answers every connection with this instead of a link ("401 Unauthorized"), as the panel or a proxy does
    public string? Refuse { get; set; }

    public FakePanel()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    public Uri Url => new($"ws://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/agent");

    // How many links the agent opened: more than one means it reconnected
    public int Accepted => Volatile.Read(ref _accepted);

    // The next link the agent opens
    public async Task<Link> NextLinkAsync()
    {
        using var timeout = new CancellationTokenSource(Wait);
        return await _links.Reader.ReadAsync(timeout.Token);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
            _ = Task.Run(() => HandshakeAsync(client));
        }
    }

    // The HTTP upgrade as RFC 6455 has it, then the stream is a WebSocket
    private async Task HandshakeAsync(TcpClient client)
    {
        NetworkStream stream = client.GetStream();
        var request = new StringBuilder();
        var one = new byte[1];
        while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(one) == 0)
                return;
            request.Append((char)one[0]);
        }
        if (Refuse is string refuse)
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {refuse}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            Interlocked.Increment(ref _accepted);
            client.Close();
            return;
        }
        string key = request.ToString().Split("\r\n").First(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))["Sec-WebSocket-Key:".Length..].Trim();
        string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
        var link = new Link(client, WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.Zero }), request.ToString());
        lock (_all)
            _all.Add(link);
        Interlocked.Increment(ref _accepted);
        await _links.Writer.WriteAsync(link);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        lock (_all)
            _all.ForEach(link => link.Dispose());
    }

    public sealed class Link : IDisposable
    {
        private readonly TcpClient _client;

        public Link(TcpClient client, WebSocket socket, string request)
        {
            _client = client;
            Socket = socket;
            Request = request;
        }

        public WebSocket Socket { get; }
        public string Request { get; }   // The upgrade request, with its headers

        // The next text message the agent sent, or null when it closed the link (answered with a close, as the panel does)
        public async Task<string?> ReceiveAsync()
        {
            using var timeout = new CancellationTokenSource(Wait);
            var buffer = new byte[64 * 1024];
            using var message = new MemoryStream();
            while (true)
            {
                WebSocketReceiveResult received = await Socket.ReceiveAsync(buffer, timeout.Token);
                if (received.MessageType == WebSocketMessageType.Close)
                {
                    if (Socket.State == WebSocketState.CloseReceived)
                        await Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", timeout.Token);
                    return null;
                }
                message.Write(buffer, 0, received.Count);
                if (received.EndOfMessage)
                    return Encoding.UTF8.GetString(message.ToArray());
            }
        }

        // The next message, which must be JSON of this type
        public async Task<JsonElement> ReceiveAsync(string type)
        {
            string text = await ReceiveAsync() ?? throw new InvalidOperationException($"The agent closed the link instead of sending a {type}.");
            JsonElement message = JsonDocument.Parse(text).RootElement;
            Assert.Equal(type, message.GetProperty("type").GetString());
            return message;
        }

        public Task SendAsync(string text) => Socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

        // What the panel answers a hello with
        public async Task WelcomeAsync()
        {
            await ReceiveAsync("hello");
            await SendAsync("""{"type":"welcome","protocol":1,"server":"Test"}""");
        }

        // Closes the link with a reason, as the panel does over something it was sent
        public Task CloseAsync(WebSocketCloseStatus status, string reason) => Socket.CloseOutputAsync(status, reason, CancellationToken.None);

        public void Dispose()
        {
            Socket.Abort();
            Socket.Dispose();
            _client.Dispose();
        }
    }
}
