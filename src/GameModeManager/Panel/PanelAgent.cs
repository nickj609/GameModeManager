// Included libraries
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using GameModeManager.Shared.Models;
using Microsoft.Extensions.Logging;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities;

// Declare namespace
namespace GameModeManager.Panel
{
    // Define class
    // The web panel's agent (Panel in GameModeManager.json, off by default). It connects out to the panel, so the game host
    // opens no port and the panel never uses RCON over the internet. Threads: PanelConnection's loop runs on a background task;
    // everything here that touches CounterStrikeSharp (commands, the status, events) runs on the game thread, reached through
    // Server.NextWorldUpdate, which an empty, hibernating server still runs (NextFrame and its timers wait for a player). The
    // console's RCON call is the one async step, and it uses no CounterStrikeSharp call.
    public class PanelAgent : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private PanelReport _report;
        private PanelCommands _commands;
        private PanelData _data;
        private GameModeEvents _events;
        private StringLocalizer _localizer;
        private ILogger<PanelAgent> _logger;
        // The panel's requests wait here and the game thread takes a few a frame: a burst (a full server opening their Store
        // at once) spreads over frames instead of lengthening one tick. Each answers a few milliseconds later, unseen
        private readonly ConcurrentQueue<(PanelCommand Command, long Arrived)> _waiting = new();
        private int _draining;   // 1 while a Drain is scheduled
        private const int PerFrame = 2;
        private const double FrameBudgetMs = 1.0;
        private const double SlowMs = 2.0;   // A request taking longer on the game thread is logged, to find what to move off it
        private const double SlowStatusMs = 5.0;   // The same for a status, which reads much more: logged once a map
        private static readonly TimeSpan TooLate = TimeSpan.FromSeconds(12);   // The panel stops waiting after 15
        private static readonly TimeSpan AwakeFor = TimeSpan.FromMinutes(3);   // The longest a map change holds players
        private const string MapChanging = "The map is changing: try again in a few seconds.";
        private const string CameTooLate = "The server was busy for too long, so nothing was changed.";
        private const string TooLarge = "The answer is too large to send to the panel.";
        private Config _config = new();
        private volatile PanelAllow _allow = PanelAllow.Everything;   // Read on the connection's task
        private List<string> _allowUnknown = new();

        // Define class constructor
        public PanelAgent(PanelReport report, PanelCommands commands, PanelData data, GameModeEvents events, StringLocalizer localizer, ILogger<PanelAgent> logger)
        {
            _report = report;
            _commands = commands;
            _data = data;
            _events = events;
            _localizer = localizer;
            _logger = logger;
        }

        // Define class properties
        private PanelConnection? _connection;
        private System.Threading.Timer? _statusTimer;   // Not CounterStrikeSharp's: those stop while the server hibernates
        private volatile bool _stopped;
        private DateTime? _awakeUntil;
        private CancellationTokenSource _consoleStop = new();
        private bool _statusQueued;
        private BasePlugin? _plugin;
        private readonly PanelStatusOrder _statusOrder = new();
        private bool _slowStatusLogged;
        private bool _failedStatusLogged;
        private volatile bool _largeStatusLogged;   // Set on a background task, reset on the game thread

        // From a map's end until the next one's game rules are found, a status would read the old map's: none is built then,
        // and no command that changes the game runs (Handle). Set on the game thread, read on the connection's task too
        private volatile bool _mapChanging;
        private int _mapsEnded;

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
            _allow = PanelAllow.From(config.Panel.Allow, out _allowUnknown);
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            if (!_config.Panel.Enabled)
                return;

            PanelSecrets? secrets = ReadSecrets();
            if (secrets == null)
                return;
            if (!Uri.TryCreate(_config.Panel.Url, UriKind.Absolute, out Uri? url) || (url.Scheme != "wss" && url.Scheme != "ws"))
            {
                _logger.LogError("[Panel] Panel.Url must be the panel's wss:// agent address, like wss://agent.example.com/agent. The panel is off.");
                return;
            }
            if (url.Scheme == "ws" && !IsLocal(url))
            {
                _logger.LogError("[Panel] Panel.Url is ws://, so this server's token would cross the internet unencrypted. Use the panel's wss:// address. The panel is off.");
                return;
            }
            if (url.Scheme == "ws" && !url.IsLoopback)
                _logger.LogWarning("[Panel] Panel.Url is ws://, not wss://: the link isn't encrypted, and only a panel in Development mode takes it.");
            if (_allowUnknown.Count > 0)
                _logger.LogWarning("[Panel] Panel.Allow has {Names}, which aren't command groups. The groups are all, {Groups}.",
                    string.Join(", ", _allowUnknown), string.Join(", ", PanelAllow.Groups.Keys));
            if (!_allow.AllowsEverything)
                _logger.LogInformation("[Panel] Panel.Allow: the panel may send {Groups}; it may always read the status",
                    _allow.AllowedGroups.Any() ? string.Join(", ", _allow.AllowedGroups) : "nothing else");

            _data.Changed = () => Server.NextWorldUpdate(QueueStatus);
            // With Panel.Allow, so the panel turns off what this server would refuse
            string hello = PanelHello.Json(_config.Panel.ServerName, plugin.ModuleVersion, CounterStrikeSharp.API.Api.GetVersionString(), _allow);

            _connection = new PanelConnection(url, secrets, hello, OnCommand, () => Server.NextWorldUpdate(SendStatus), _logger);
            _connection.Start();
            // Runs through map changes too: SendStatus skips them
            _statusTimer = new System.Threading.Timer(_ => Server.NextWorldUpdate(OnStatusTimer), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
            Subscribe();
            _plugin = plugin;
            plugin.RegisterListener<Listeners.OnMapEnd>(OnMapEnd);
            // The last player leaving is shown now, not when someone joins and the server wakes
            plugin.RegisterListener<Listeners.OnServerHibernationUpdate>(_ => QueueStatus());
            plugin.RegisterEventHandler<EventPlayerDisconnect>((_, _) =>
            {
                QueueStatus();
                return HookResult.Continue;
            });
            plugin.AddCommandListener("say", OnSay, HookMode.Post);
            plugin.AddCommandListener("say_team", OnSayTeam, HookMode.Post);
            _logger.LogInformation("[Panel] Connecting to the panel as {Server}", _config.Panel.ServerName);
        }

        // Called from Plugin.Unload: stops the link so a reload doesn't leave two
        public void Stop()
        {
            if (_connection == null)
                return;
            _stopped = true;   // What already waits for the game thread does nothing on an unloaded plugin
            _waiting.Clear();
            Unsubscribe();
            _statusTimer?.Dispose();
            Hibernation.Release(nameof(PanelAgent));
            _plugin?.RemoveCommandListener("say", OnSay, HookMode.Post);
            _plugin?.RemoveCommandListener("say_team", OnSayTeam, HookMode.Post);
            _plugin = null;
            _consoleStop.Cancel();
            _connection.Stop();
            _connection = null;
        }

        // Define on map start behavior
        // GameRules finds the new map's game rules a second after it starts: the status waits for them, then goes out
        // (not a CounterStrikeSharp timer: a server that empties as the map changes hibernates before it fires, and would refuse
        // the panel's commands until someone joined)
        public void OnMapStart(string mapName)
        {
            if (_plugin == null)
                return;

            _slowStatusLogged = false;
            _failedStatusLogged = false;
            _largeStatusLogged = false;
            int ended = _mapsEnded;
            _ = Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ => Server.NextWorldUpdate(() =>
            {
                if (ended != _mapsEnded)
                    return;   // This map ended already: the next one's start sends it
                _mapChanging = false;
                SendStatus();
            }), TaskScheduler.Default);
        }

        private void OnStatusTimer()
        {
            if (_stopped)
                return;
            if (_awakeUntil < DateTime.UtcNow && !_mapChanging)
            {
                _awakeUntil = null;
                Hibernation.Release(nameof(PanelAgent));
            }
            QueueStatus();
        }

        // A command that changes the game on an empty server: a countdown, and the map change after it, need its timers
        private void KeepAwake()
        {
            if (!ServerExtensions.IsServerEmpty())
                return;
            _awakeUntil = DateTime.UtcNow + AwakeFor;
            Hibernation.Hold(nameof(PanelAgent));
        }

        private void OnMapEnd()
        {
            _mapsEnded++;
            _mapChanging = true;
        }

        // Define class methods
        // panel-secrets.json next to GameModeManager.json: never in the main config, which the server repo keeps in git
        private PanelSecrets? ReadSecrets()
        {
            string root = new FileInfo(typeof(BasePlugin).Assembly.Location).Directory!.Parent!.FullName;
            string path = Path.Combine(root, "configs", "plugins", "GameModeManager", Path.GetFileName(_config.Panel.SecretsFile));
            if (!File.Exists(path))
            {
                _logger.LogError("[Panel] {File} is missing next to GameModeManager.json: it holds the panel token. The panel is off.", Path.GetFileName(path));
                return null;
            }
            try
            {
                PanelSecrets? secrets = JsonSerializer.Deserialize<PanelSecrets>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (string.IsNullOrWhiteSpace(secrets?.Token))
                {
                    _logger.LogError("[Panel] {File} has no Token. The panel is off.", Path.GetFileName(path));
                    return null;
                }
                return secrets;
            }
            catch (JsonException error)
            {
                _logger.LogError("[Panel] {File} isn't valid JSON ({Error}). The panel is off.", Path.GetFileName(path), error.Message);
                return null;
            }
        }

        // This computer or the local network: an IP address from a private range, or a name with no dots (a Docker service)
        private static bool IsLocal(Uri url)
        {
            if (url.IsLoopback)
                return true;
            if (!System.Net.IPAddress.TryParse(url.DnsSafeHost, out System.Net.IPAddress? ip))
                return !url.DnsSafeHost.Contains('.');
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                return ip.IsIPv6UniqueLocal || ip.IsIPv6LinkLocal;
            byte[] b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }

        // From the connection's task: into the queue, and one Drain on the game thread's next frame if none is scheduled.
        // While the map changes, a command that changes the game is refused here at once: no frame runs while the next map
        // loads, so waiting for Handle would answer after the panel stopped waiting
        private void OnCommand(PanelCommand command)
        {
            // Panel.Allow, the owner's limit: refused here, so it never reaches the game thread. Logged, as a refused command
            // can be the first sign that someone broke into the panel
            if (!_allow.Allows(command.Name))
            {
                string group = PanelAllow.GroupOf(command.Name) ?? command.Name;
                _logger.LogInformation("[Panel] {Admin} ({SteamId}): {Command} refused, Panel.Allow leaves out {Group}", command.AdminName, command.AdminSteamId, command.Name, group);
                Reply(command, PanelResult.Refused(PanelProtocol.Plain(_localizer.Localize("panel.not-allowed", group), 256)));
                return;
            }
            if (_mapChanging && command.ChangesTheGame())
            {
                Reply(command, PanelResult.Refused(MapChanging));
                return;
            }
            _waiting.Enqueue((command, Stopwatch.GetTimestamp()));
            if (Interlocked.Exchange(ref _draining, 1) == 0)
                Server.NextWorldUpdate(Drain);
        }

        // On the game thread: up to PerFrame requests, or FrameBudgetMs of them, then the rest next frame
        private void Drain()
        {
            if (_stopped)
                return;
            long started = Stopwatch.GetTimestamp();
            for (int done = 0; done < PerFrame && Stopwatch.GetElapsedTime(started).TotalMilliseconds < FrameBudgetMs && _waiting.TryDequeue(out var waiting); done++)
            {
                PanelCommand command = waiting.Command;
                long one = Stopwatch.GetTimestamp();
                // The panel has told the admin it got no answer: run now, a map change would land in the middle of a match
                if (IsTooLate(waiting.Arrived, one))
                {
                    _logger.LogWarning("[Panel] {Admin} ({SteamId}): {Command} waited too long for the game, so it wasn't run", command.AdminName, command.AdminSteamId, command.Name);
                    Reply(command, PanelResult.Refused(CameTooLate));
                    continue;
                }
                try
                {
                    Handle(command);
                }
                catch (Exception error)
                {
                    // Answered, so the panel says it failed (it may have half run) rather than that it timed out
                    _logger.LogError(error, "Panel: {Command} failed", command.Name);
                    Reply(command, PanelResult.Failed());
                }
                double took = Stopwatch.GetElapsedTime(one).TotalMilliseconds;
                if (took > SlowMs)
                    _logger.LogWarning("Panel: {Command} took {Ms:0.0} ms on the game thread", command.Name, took);
            }
            if (!_waiting.IsEmpty)
            {
                Server.NextWorldUpdate(Drain);
                return;
            }
            Volatile.Write(ref _draining, 0);
            // One may have come in after the queue looked empty: it isn't left waiting
            if (!_waiting.IsEmpty && Interlocked.Exchange(ref _draining, 1) == 0)
                Server.NextWorldUpdate(Drain);
        }

        internal static bool IsTooLate(long arrived, long now) => Stopwatch.GetElapsedTime(arrived, now) > TooLate;

        // On the game thread
        private void Handle(PanelCommand command)
        {
            // Not between maps (one queued just before the map ended, or drained in the 2 seconds after the next one starts):
            // it would act on a map that isn't there yet, as the new mode's cfg undoing a setting or a kick missing someone
            // who is reconnecting. Refused, so the panel says so and the admin can try again
            if (_mapChanging && command.ChangesTheGame())
            {
                Reply(command, PanelResult.Refused(MapChanging));
                return;
            }
            if (command.Name == "console")
            {
                RunConsole(command);
                return;
            }
            // A page of a plugin's data: looked up here, read from its database on a background task, answered from there.
            // Reading changes nothing, so no new status follows.
            if (command.Name == "query")
            {
                _data.Query(command, result => Reply(command, result), _consoleStop.Token);
                return;
            }
            // A player's own WeaponPaints skins: read or saved on a background task; nothing in the status changes
            if (command.Name is "skins" or "skin_set")
            {
                _data.Skins(command, result => Reply(command, result), _consoleStop.Token);
                return;
            }
            // A player's own cs2-store credits and items: read, or one action through the store's API
            if (command.Name is "store" or "store_do")
            {
                _data.Store(command, result => Reply(command, result), _consoleStop.Token);
                return;
            }
            // Who someone is on this server, for the panel's roles: asked for the person signing in, changes nothing
            if (command.Name == "whois")
            {
                Reply(command, Whois(command.Arg("steamid")));
                return;
            }
            KeepAwake();
            PanelResult result = _commands.Run(command);
            Reply(command, result);
            QueueStatus();
        }

        // The admin flags and groups CounterStrikeSharp's AdminManager has for a SteamID on this server: CS2-SimpleAdmin's
        // admins (it loads them into AdminManager), admins.json and admin_groups.json, group flags merged in. The panel gives
        // that person what the same flags give in game.
        private static PanelResult Whois(string steamId)
        {
            if (!PanelData.IsSteamId(steamId) || !ulong.TryParse(steamId, out ulong id))
                return PanelResult.Refused("That isn't a SteamID64.");
            AdminData? admin = AdminManager.GetPlayerAdminData(new SteamID(id));
            return new PanelResult
            {
                Ok = true,
                Data = new PanelDataPage
                {
                    Columns = new() { new("flags", "Flags"), new("groups", "Groups"), new("immunity", "Immunity", "number") },
                    Rows = new()
                    {
                        new()
                        {
                            ["flags"] = admin == null ? "" : string.Join(' ', admin.GetAllFlags().OrderBy(f => f)),
                            ["groups"] = admin == null ? "" : string.Join(' ', admin.Groups.OrderBy(g => g)),
                            ["immunity"] = (admin?.Immunity ?? 0).ToString()
                        }
                    },
                    Total = 1
                }
            };
        }

        // The status follows the answer, and everything changed in one frame goes in one status
        private void QueueStatus()
        {
            if (_statusQueued)
                return;
            _statusQueued = true;
            Server.NextWorldUpdate(() =>
            {
                _statusQueued = false;
                SendStatus();
            });
        }

        private void Reply(PanelCommand command, PanelResult result)
        {
            result.Id = command.Id;
            _connection?.SendResult(ResultJson(result));
        }

        // A result as the panel takes it: one over its 1 MB limit would end the link, so it's answered with a refusal instead
        internal static string ResultJson(PanelResult result)
        {
            string json = JsonSerializer.Serialize(result, PanelProtocol.Json);
            return PanelConnection.Fits(json) ? json : JsonSerializer.Serialize(new PanelResult { Id = result.Id, Message = TooLarge }, PanelProtocol.Json);
        }

        // On the game thread. Not while the map changes: the map's start sends one once the game rules are back.
        // Only the reading is done here: the status is plain data once built, so it's made into JSON on a background task.
        private void SendStatus()
        {
            if (_stopped || _mapChanging || _connection is not { Connected: true } connection)
                return;
            PanelStatus status;
            long started = Stopwatch.GetTimestamp();
            try
            {
                string? consoleProblem = _allow.Allows("console") ? PanelConsole.Where(_config.Panel.Console).Problem : "Panel.Allow in GameModeManager.json leaves out the console.";
                status = _report.Build(consoleProblem);
            }
            catch (Exception error)
            {
                // Between maps some of the game's state isn't there yet; the next status will be. One that never can be built
                // (a game update moved what it reads) leaves the panel without this server, so the log says why
                StatusFailed(error);
                return;
            }
            double took = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (took > SlowStatusMs && !_slowStatusLogged)
            {
                _slowStatusLogged = true;
                _logger.LogWarning("Panel: the status took {Ms:0.0} ms on the game thread (logged once a map)", took);
            }

            long number = _statusOrder.Next();
            _ = Task.Run(() =>
            {
                try
                {
                    string json = JsonSerializer.Serialize(new { type = "status", status }, PanelProtocol.Json);
                    if (!PanelConnection.Fits(json))
                    {
                        // The panel would end the link for it, and every status after would do the same
                        if (!_largeStatusLogged)
                            _logger.LogWarning("[Panel] The status is over the panel's 1 MB limit, so the panel isn't getting it (logged once a map). Fewer maps, modes or settings make it smaller.");
                        _largeStatusLogged = true;
                        return;
                    }
                    _statusOrder.Send(number, () => connection.SendStatus(json));
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    StatusFailed(error);
                }
            });
        }

        private void StatusFailed(Exception error)
        {
            if (!_failedStatusLogged)
                _logger.LogWarning("[Panel] This server's status couldn't be sent to the panel (logged once a map): {Error}", error.Message);
            _failedStatusLogged = true;
        }

        // The console: checked and read on the game thread, then RCON off it. The answer is a JSON string, so sending it from
        // the background task is safe.
        private void RunConsole(PanelCommand command)
        {
            string line = command.Arg("line");
            if (PanelConsole.Refuse(line) is string refused)
            {
                Reply(command, PanelResult.Refused(refused));
                return;
            }
            var (target, problem) = PanelConsole.Where(_config.Panel.Console);
            if (target == null)
            {
                Reply(command, PanelResult.Refused(problem ?? "The console isn't available."));
                return;
            }

            _logger.LogInformation("[Panel] {Admin} ({SteamId}) console: {Line}", command.AdminName, command.AdminSteamId, line.Trim());
            CancellationToken stop = _consoleStop.Token;
            _ = Task.Run(async () =>
            {
                PanelResult result;
                bool sent = false;
                try
                {
                    string output = await PanelConsole.RunAsync(target, line.Trim(), stop, () => sent = true);
                    result = new PanelResult { Ok = true, Message = "Sent.", Output = output };
                }
                catch (Exception error) when (error is IOException or System.Net.Sockets.SocketException or OperationCanceledException or InvalidOperationException or InvalidDataException or EndOfStreamException)
                {
                    // Once the server has the line, only its answer is missing (a slow server, or a line that ends the link)
                    result = PanelResult.Refused(sent ? "The server didn't answer. The command may have run, so check before trying again."
                        : error is OperationCanceledException
                        ? "RCON didn't answer in time."
                        : $"Couldn't reach this server's RCON ({error.Message}). Is the server started with -usercon?");
                }
                Reply(command, result);
            });
        }

        // GameModeManager's events, for the panel's Recent events (English, like the log)
        private void Subscribe()
        {
            _events.ModeChanged += OnModeChanged;
            _events.MapChanging += OnMapChanging;
            _events.NextMapSet += OnNextMapSet;
            _events.SettingChanged += OnSettingChanged;
            _events.ValueSettingChanged += OnValueSettingChanged;
            _events.ActionRun += OnActionRun;
            _events.VoteFinished += OnVoteFinished;
            _events.RoundRestored += OnRoundRestored;
            _events.WarmupStarted += OnWarmupStarted;
            _events.WarmupEnded += OnWarmupEnded;
        }

        private void Unsubscribe()
        {
            _events.ModeChanged -= OnModeChanged;
            _events.MapChanging -= OnMapChanging;
            _events.NextMapSet -= OnNextMapSet;
            _events.SettingChanged -= OnSettingChanged;
            _events.ValueSettingChanged -= OnValueSettingChanged;
            _events.ActionRun -= OnActionRun;
            _events.VoteFinished -= OnVoteFinished;
            _events.RoundRestored -= OnRoundRestored;
            _events.WarmupStarted -= OnWarmupStarted;
            _events.WarmupEnded -= OnWarmupEnded;
        }

        private void OnModeChanged(IMode old, IMode current) => Event("mode", $"Mode changed to {current.Name}");
        private void OnMapChanging(string map) => Event("map", $"Map changing to {map}");
        private void OnNextMapSet(string next) => Event("next", $"Next: {next}");
        private void OnSettingChanged(ISetting setting, bool on) => Event("setting", $"{setting.DisplayName} turned {(on ? "on" : "off")}");
        private void OnValueSettingChanged(IValueSetting setting, string label) => Event("setting", $"{setting.Name} set to {label}");
        private void OnActionRun(IGameAction action) => Event("action", $"Action {action.Name} run");
        private void OnVoteFinished(string title, bool passed, int yes, int no) =>
            Event("vote", $"Vote {(passed ? "passed" : "failed")} ({yes} yes, {no} no): {PanelProtocol.Plain(title, 256)}");
        private void OnRoundRestored(int round) => Event("round", $"Back to the start of round {round}");
        private void OnWarmupStarted(IMode mode) => Event("warmup", $"Warmup started: {mode.Name}");
        private void OnWarmupEnded() => Event("warmup", "Warmup ended");

        // Chat, for the panel's chat log (staff with @css/chat read it there). Sent as it happens; the panel keeps it.
        private HookResult OnSay(CCSPlayerController? player, CounterStrikeSharp.API.Modules.Commands.CommandInfo info) => Chat(player, info, false);
        private HookResult OnSayTeam(CCSPlayerController? player, CounterStrikeSharp.API.Modules.Commands.CommandInfo info) => Chat(player, info, true);

        private HookResult Chat(CCSPlayerController? player, CounterStrikeSharp.API.Modules.Commands.CommandInfo info, bool teamOnly)
        {
            if (_connection?.Connected != true || player == null || !player.IsValid || player.IsBot || player.AuthorizedSteamID == null)
                return HookResult.Continue;
            string text = PanelProtocol.Plain(info.GetArg(1), 256);
            if (text.Length == 0)
                return HookResult.Continue;
            _connection.Send(JsonSerializer.Serialize(new
            {
                type = "chat",
                steamId = player.AuthorizedSteamID.SteamId64.ToString(),
                name = PanelProtocol.Plain(player.PlayerName, 128),
                team = PanelServerData.TeamName(player.TeamNum),
                text,
                teamOnly,
                at = DateTimeOffset.UtcNow
            }, PanelProtocol.Json));
            return HookResult.Continue;
        }

        private void Event(string name, string text)
        {
            if (_connection?.Connected != true)
                return;
            _connection.Send(JsonSerializer.Serialize(new { type = "event", name, text, at = DateTimeOffset.UtcNow }, PanelProtocol.Json));
            QueueStatus();
        }
    }

    // Define class
    // Statuses are made into JSON on background tasks, which can finish out of order. A status is sent whole, so one that
    // finishes after a newer one was sent is dropped: the panel never goes back to an older state.
    internal sealed class PanelStatusOrder
    {
        private readonly object _lock = new();
        private long _built;
        private long _sent;

        // As a status is built: its number, higher than any before
        public long Next() => Interlocked.Increment(ref _built);

        // Runs send unless a newer status went first. True when it ran.
        public bool Send(long number, Action send)
        {
            lock (_lock)
            {
                if (number <= _sent)
                    return false;
                _sent = number;
                send();
                return true;
            }
        }
    }
}
