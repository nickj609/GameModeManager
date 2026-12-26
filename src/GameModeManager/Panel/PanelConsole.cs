// Included libraries
using System.Text;
using System.Text.RegularExpressions;
using System.Net.Sockets;
using CounterStrikeSharp.API.Modules.Cvars;

// Declare namespace
namespace GameModeManager.Panel
{
    // Define class
    // The web panel owner's console. CounterStrikeSharp can't read the server console's output, but the game's own RCON returns
    // it, so each line goes through RCON on this server's own address: never over the internet, and the panel never holds the
    // password. Where reads ConVars on the game thread; RunAsync talks to the socket and must not touch CounterStrikeSharp.
    public static class PanelConsole
    {
        // Define class properties
        private const int Auth = 3, AuthResponse = 2, ExecCommand = 2;
        // The panel blocks the same (CommandService.ConsoleBlocked): the passwords anywhere in the line, and rcon as a word
        private static readonly string[] Passwords = { "rcon_password", "sv_password", "tv_password", "tv_relaypassword" };

        public sealed record Target(string Host, int Port, string Password);

        // Define class methods
        // On the game thread: where RCON listens, or why the console can't work
        public static (Target? Target, string? Problem) Where(bool enabled)
        {
            if (!enabled)
                return (null, "The console is off. To turn it on, set Panel.Console to true in GameModeManager.json, add -usercon to the server's launch options, set an rcon_password (in server.cfg), and restart the server.");
            string password = ConVar.Find("rcon_password")?.StringValue ?? "";
            if (password.Length == 0)
                return (null, "RCON isn't set up on this server: start it with -usercon and set rcon_password.");
            int port = ConVar.Find("hostport")?.GetPrimitiveValue<int>() ?? 27015;
            string ip = ConVar.Find("ip")?.StringValue ?? "";
            string host = ip.Length == 0 || ip is "0.0.0.0" or "localhost" ? "127.0.0.1" : ip;
            return (new Target(host, port, password), null);
        }

        // Lines that would show or change the passwords that guard the server
        public static string? Refuse(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
                return "Type a command.";
            if (trimmed.Length > 512 || trimmed.Contains('\n') || trimmed.Contains('\r'))
                return "One command, up to 512 characters.";
            // The panel refuses them too. RCON ends a line at a NUL, so the log would show more than ran; a tab is a space
            if (trimmed.Any(c => char.IsControl(c) && c != '\t'))
                return "A command can't have control characters.";
            // Anywhere in the line, as ; runs several commands. This stops slips: the console is full control of the server
            if (trimmed.Split(new[] { ' ', ';', '"', '\t' }).Any(word => word.Equals("rcon", StringComparison.OrdinalIgnoreCase))
                || Passwords.Any(name => trimmed.Contains(name, StringComparison.OrdinalIgnoreCase)))
                return "The panel doesn't send commands that show or change the server's passwords.";
            return null;
        }

        // Off the game thread. Returns the output (cut at PanelProtocol.MaxOutputChars) or throws with a reason. sent: the line
        // is on its way, so from there it may have run, whatever comes back.
        public static async Task<string> RunAsync(Target target, string line, CancellationToken stop, Action? sent = null)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var client = new TcpClient();
            await client.ConnectAsync(target.Host, target.Port, timeout.Token);
            using NetworkStream stream = client.GetStream();

            await WriteAsync(stream, 1, Auth, target.Password, timeout.Token);
            while (true)
            {
                var (id, type, _) = await ReadAsync(stream, timeout.Token);
                if (type != AuthResponse)
                    continue;   // An empty response comes before the auth answer
                if (id == -1)
                    throw new InvalidOperationException("RCON refused the password (rcon_password changed?).");
                break;
            }

            sent?.Invoke();
            await WriteAsync(stream, 2, ExecCommand, line, timeout.Token);

            // The reply can come in several packets; it's done once nothing more arrives for a moment
            TimeSpan first = IsSetting(line) ? TimeSpan.FromMilliseconds(800) : TimeSpan.FromSeconds(3);
            var output = new StringBuilder();
            while (output.Length < PanelProtocol.MaxOutputChars)
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                idle.CancelAfter(output.Length == 0 ? first : TimeSpan.FromMilliseconds(400));
                try
                {
                    var (_, _, body) = await ReadAsync(stream, idle.Token);
                    output.Append(body);
                }
                catch (OperationCanceledException) when (!timeout.IsCancellationRequested)
                {
                    break;
                }
            }
            string text = output.ToString();
            return text.Length > PanelProtocol.MaxOutputChars ? text[..PanelProtocol.MaxOutputChars] + "\n(cut)" : text.TrimEnd();
        }

        // One of the game's settings with a value ("mp_roundtime 5"): it prints nothing, so there's little to wait for
        internal static bool IsSetting(string line) => Regex.IsMatch(line, @"^(mp|sv|bot|ammo|cash|ff|weapon|tv|spec|inferno|healthshot|molotov)_\w+\s+[^;\s][^;]*$", RegexOptions.IgnoreCase);

        // Source RCON packet: size, id, type, body, two zero bytes (little-endian)
        private static async Task WriteAsync(NetworkStream stream, int id, int type, string body, CancellationToken stop)
        {
            byte[] text = Encoding.UTF8.GetBytes(body);
            byte[] packet = new byte[14 + text.Length];
            BitConverter.TryWriteBytes(packet.AsSpan(0), 10 + text.Length);
            BitConverter.TryWriteBytes(packet.AsSpan(4), id);
            BitConverter.TryWriteBytes(packet.AsSpan(8), type);
            text.CopyTo(packet, 12);
            await stream.WriteAsync(packet, stop);
        }

        private static async Task<(int Id, int Type, string Body)> ReadAsync(NetworkStream stream, CancellationToken stop)
        {
            byte[] header = new byte[4];
            await stream.ReadExactlyAsync(header, stop);
            int size = BitConverter.ToInt32(header);
            if (size < 10 || size > 1024 * 1024)
                throw new InvalidDataException("RCON sent a packet that doesn't look right.");
            byte[] rest = new byte[size];
            await stream.ReadExactlyAsync(rest, stop);
            int id = BitConverter.ToInt32(rest, 0);
            int type = BitConverter.ToInt32(rest, 4);
            string body = Encoding.UTF8.GetString(rest, 8, Math.Max(0, size - 10));
            return (id, type, body);
        }
    }
}
