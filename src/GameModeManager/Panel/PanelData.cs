// Included libraries
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Panel
{
    // Define classes
    // One plugin whose data the panel's Moderation page shows. Each lives in Integrations/<Plugin>/<Plugin>Data.cs and
    // holds that plugin's allow-listed queries and console commands; nothing else reaches its database.
    public abstract class PluginDataSource
    {
        public abstract string Id { get; }
        public abstract string Name { get; }
        public abstract string Folder { get; }                  // plugins/<Folder>: installed and loaded?
        public abstract List<PanelDataList> Lists { get; }

        // On the game thread (it may ask the plugin's API): the database, or why it can't be read
        public abstract (PluginDatabase? Database, string? Problem) Connect();

        // A list's fixed query for this filter and search, or null for an unknown list
        public abstract DataQuery? Query(string list, string filter, string search);

        // The same with the command's other arguments, for the lists that take more (K4-System's K/D and HS% boards: "min")
        public virtual DataQuery? Query(string list, string filter, string search, PanelCommand command) => Query(list, filter, search);

        // The console line for a write, from checked arguments (SteamID64, minutes, reason ...), or null when not offered
        public virtual string? Command(string list, string action, PanelCommand command) => null;

        // Why an action can't run right now (a player who has to be on this server), checked on the game thread before Command
        public virtual string? Refusal(string list, string action, PanelCommand command) => null;

        // A table to really read before the plugin counts as available, where the panel compares the servers' databases; and
        // what tells two servers' data apart, from the database it's in
        public virtual string? ProbeTable => null;
        public virtual string Identity(string database) => database;

        // This server as the plugin's database names it, where its rows say which server they came from (CS2-SimpleAdmin's
        // bans): the panel matches the two. Null when the plugin has no such name or doesn't know it yet.
        public virtual string? ServerKey => null;

        public sealed record Health(string Connection, string? Database, string? Problem);
        private volatile Health? _health;
        private int _checking;

        // What the last check of this database found; null until the first one is done. Starts the next check on a background
        // task, and calls changed (from there) when it finds something new.
        public Health? Check(PluginDatabase database, Action<string> failed, Action changed)
        {
            string table = ProbeTable!, connection = $"{database.ConnectionString}|{table}";
            if (Interlocked.Exchange(ref _checking, 1) == 0)
                _ = Task.Run(async () =>
                {
                    Health? before = _health;
                    try
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        _health = new Health(connection, await database.IdentifyAsync(table, timeout.Token), null);
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        _health = new Health(connection, null, $"{Name}'s database can't be reached. The server's log says why.");
                        if (before != _health)
                            failed(error.Message);
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _checking, 0);
                    }
                    if (before != _health)
                        changed();
                });
            return _health is { } health && health.Connection == connection ? health : null;
        }
    }

    public sealed record DataQuery(List<PanelDataColumn> Columns, string Select, string Count, Dictionary<string, object?> Parameters,
        Func<string, object?, string?> Format);

    // Define class
    // The Moderation page's data: GameModeManager is the only database client (the panel holds no credentials), reading
    // with each plugin's own settings. Status lists what's installed; "query" reads a page off the game thread; "moderate"
    // runs the plugin's console command on the game thread.
    public class PanelData : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private ILogger<PanelData> _logger;
        private Config _config = new();

        // Define class constructor
        public PanelData(ILogger<PanelData> logger)
        {
            _logger = logger;
        }

        // Define class properties
        private readonly List<PluginDataSource> _sources = new()
        {
            new Integrations.SimpleAdmin.SimpleAdminData(),
            new Integrations.VIPCore.VipCoreData(),
            new WeaponPaintsData(),
            new Integrations.K4System.K4SystemData(),
            new StoreData()
        };

        // The connections found at the last status, so a query (off the game thread) needn't ask again
        private readonly Dictionary<string, PluginDatabase> _databases = new();
        private readonly object _lock = new();
        private DateTime _checkedAt = DateTime.MinValue;
        private volatile bool _recheck;
        private string _loaded = "";
        private bool _betweenRounds;   // Game thread only, with the next
        private readonly HashSet<string> _refreshLater = new();

        // Called off the game thread when the status should be sent again (a database check found something new)
        public Action? Changed { get; set; }
        private List<PanelDataSource> _described = new();

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
            PluginDatabase.RequireTls = config.Panel.DatabaseTls;
            _sources.OfType<StoreData>().First().Use(config.Store);
            _sources.OfType<Integrations.K4System.K4SystemData>().First().Use(config.Store.MissionCredits);
        }

        // Define on load behavior
        // WeaponPaints takes no refresh between a round's end and the next one's start, so skins saved then are asked for again
        public void OnLoad(Plugin plugin)
        {
            if (!_config.Panel.Enabled || !_config.Panel.SkinPicker)
                return;
            plugin.RegisterEventHandler<EventRoundEnd>((_, _) =>
            {
                _betweenRounds = true;
                return HookResult.Continue;
            });
            plugin.RegisterEventHandler<EventRoundStart>((_, _) =>
            {
                _betweenRounds = false;
                if (_refreshLater.Count > 0)
                    plugin.AddTimer(1.0f, RefreshWaiting, TimerFlags.STOP_ON_MAPCHANGE);   // After WeaponPaints' own handler
                return HookResult.Continue;
            });
            // StatTrak kills, for the saves
            WeaponPaintsData skins = _sources.OfType<WeaponPaintsData>().First();
            plugin.RegisterEventHandler<EventPlayerDeath>((@event, _) =>
            {
                skins.OnDeath(@event);
                return HookResult.Continue;
            });
            plugin.RegisterEventHandler<EventPlayerDisconnect>((@event, _) =>
            {
                skins.OnDisconnect(@event);
                return HookResult.Continue;
            });
        }

        // The new map's players load their skins as they join
        public void OnMapStart(string mapName)
        {
            _betweenRounds = false;
            _refreshLater.Clear();
        }

        // Define class methods
        private void RefreshSkins(string steamId)
        {
            if (_betweenRounds)
                _refreshLater.Add(steamId);
            WeaponPaintsData.Refresh(steamId);
        }

        private void RefreshWaiting()
        {
            foreach (string steamId in _refreshLater)
                WeaponPaintsData.Refresh(steamId);
            _refreshLater.Clear();
        }

        // On the game thread, with every status. Config files are read again at most once a minute.
        public List<PanelDataSource> Describe() => new List<PanelDataSource> { PanelServerData.Describe() }.Concat(DescribePlugins()).ToList();

        private List<PanelDataSource> DescribePlugins()
        {
            if (!_config.Panel.PluginData)
                return _sources.Where(source => source.ProbeTable != null && Installed(source)).Select(source => new PanelDataSource
                {
                    Id = source.Id, Name = source.Name, Reason = "Panel.PluginData is off in GameModeManager.json."
                }).ToList();
            // Loaded or unloaded since the last look (the panel's Plugins page): described again straight away
            string loaded = string.Join(',', _sources.Where(s => PanelPlugins.Loaded(s.Folder)).Select(s => s.Id));
            if (loaded != _loaded)
                _recheck = true;
            _loaded = loaded;
            if (!_recheck && DateTime.UtcNow - _checkedAt < TimeSpan.FromSeconds(60))
                return _described;
            _recheck = false;
            _checkedAt = DateTime.UtcNow;

            var described = new List<PanelDataSource>();
            foreach (PluginDataSource source in _sources)
            {
                if (!Installed(source))
                    continue;   // Not installed: no tab
                var item = new PanelDataSource { Id = source.Id, Name = source.Name };
                if ((source is WeaponPaintsData && !_config.Panel.SkinPicker) || (source is StoreData && !_config.Panel.Store))
                {
                    lock (_lock)
                        _databases.Remove(source.Id);
                    item.Reason = $"Panel.{(source is StoreData ? "Store" : "SkinPicker")} is off in GameModeManager.json.";
                    described.Add(item);
                    continue;
                }
                try
                {
                    var (database, problem) = PanelPlugins.Loaded(source.Folder) ? source.Connect() : (null, $"{source.Name} isn't loaded.");
                    lock (_lock)
                    {
                        if (database != null)
                            _databases[source.Id] = database;
                        else
                            _databases.Remove(source.Id);
                    }
                    item.Available = database != null;
                    item.Reason = problem;
                    item.Lists = database != null ? source.Lists : new();
                    item.ServerKey = database != null ? source.ServerKey : null;
                    if (source.ProbeTable != null && database != null)
                    {
                        PluginDataSource.Health? health = source.Check(database, error => _logger.LogWarning("[Panel] {Plugin}'s database: {Error}", source.Name, error),
                            () => { _recheck = true; Changed?.Invoke(); });
                        item.Available = health?.Database != null;
                        item.Database = health?.Database is { } name ? source.Identity(name) : null;
                        item.Reason = health == null ? "Checking the database." : health.Problem;
                    }
                }
                catch (Exception error)
                {
                    // The reason may name hosts, users or paths: it stays in the server's log
                    _logger.LogWarning("[Panel] Reading {Plugin}'s settings failed: {Error}", source.Name, error.Message);
                    item.Reason = $"{source.Name}'s settings couldn't be read. The server's log says why.";
                }
                described.Add(item);
            }
            return _described = described;
        }

        // A plugin can also be loaded from plugins/disabled, with the Plugins page's Load
        private static bool Installed(PluginDataSource source) => Directory.Exists(Path.Combine(PluginDatabase.CssRoot, "plugins", source.Folder))
            || PanelPlugins.Loaded(source.Folder);

        // From the game thread; the query itself runs on a background task and the answer is sent from there
        public void Query(PanelCommand command, Action<PanelResult> reply, CancellationToken stop)
        {
            if (command.Arg("source") == PanelServerData.Id)
            {
                reply(PanelServerData.Query(command));
                return;
            }
            PluginDataSource? source = _sources.FirstOrDefault(s => s.Id == command.Arg("source"));
            PluginDatabase? database;
            lock (_lock)
                database = source != null && _databases.TryGetValue(source.Id, out PluginDatabase? found) ? found : null;
            if (source == null || database == null)
            {
                reply(PanelResult.Refused("That plugin's data can't be read on this server."));
                return;
            }
            string search = command.Arg("search").Trim();
            if (search.Length > 64)
            {
                reply(PanelResult.Refused("Search by a name or SteamID64, up to 64 characters."));
                return;
            }
            DataQuery? query = source.Query(command.Arg("list"), command.Arg("filter"), search, command);
            if (query == null)
            {
                reply(PanelResult.Refused("That list isn't offered."));
                return;
            }
            int page = int.TryParse(command.Arg("page"), out int number) && number is >= 1 and <= 10000 ? number : 1;
            const int pageSize = 25;

            _ = Task.Run(async () =>
            {
                PanelResult result;
                try
                {
                    var (rows, total) = await database.PageAsync(query.Select, query.Count, query.Parameters, page, pageSize, query.Format, stop);
                    result = new PanelResult
                    {
                        Ok = true,
                        Data = new PanelDataPage { Columns = query.Columns, Rows = rows, Page = page, PageSize = pageSize, Total = total }
                    };
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // Logged without the connection string; the panel gets the reason only
                    _logger.LogWarning("[Panel] Reading {Plugin}'s {List} failed: {Error}", source.Name, command.Arg("list"), error.Message);
                    result = PanelResult.Refused($"Couldn't read {source.Name}'s database. The server's log says why.");
                }
                reply(result);
            });
        }

        // The panel's Skins page, from the game thread: "skins" reads, "skin_set" saves. Both are for the person signed in to the
        // panel (AdminSteamId, which the panel takes from their Steam sign-in): no argument names another player, so nobody can
        // change someone else's skins. The database work runs on a background task, as Query's does.
        public void Skins(PanelCommand command, Action<PanelResult> reply, CancellationToken stop)
        {
            WeaponPaintsData source = _sources.OfType<WeaponPaintsData>().First();
            PluginDatabase? database;
            lock (_lock)
                database = _databases.GetValueOrDefault(source.Id);
            if (!_config.Panel.PluginData || !_config.Panel.SkinPicker || database == null || !PanelPlugins.Loaded(source.Folder))
            {
                reply(PanelResult.Refused("Skins can't be changed on this server right now."));
                return;
            }
            string steamId = command.AdminSteamId;
            if (!IsSteamId(steamId))
            {
                reply(PanelResult.Refused("Sign in to pick skins."));
                return;
            }
            bool save = command.Name == "skin_set";
            if (save && source.Wait(steamId) is string wait)
            {
                reply(PanelResult.Refused(wait));
                return;
            }
            var kills = source.KillsOf(steamId);

            _ = Task.Run(async () =>
            {
                PanelResult result;
                try
                {
                    result = save ? await source.SaveAsync(database, steamId, command, stop, kills) : await source.ReadAsync(database, steamId, command, stop);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // Logged without the connection string; the panel gets the reason only
                    _logger.LogWarning("[Panel] {Plugin}'s skins failed: {Error}", source.Name, error.Message);
                    result = PanelResult.Refused($"Couldn't reach {source.Name}'s database. The server's log says why.");
                }
                if (save && result.Ok)
                {
                    if (command.Arg("skins").Length > 0)
                        _logger.LogInformation("[Panel] {SteamId} {Plugin}: a list of skins", steamId, source.Name);
                    else
                        _logger.LogInformation("[Panel] {SteamId} {Plugin}: weapon {Weapon}, paint {Paint}", steamId, source.Name, command.Arg("weapon"), command.Arg("paint"));
                    Server.NextWorldUpdate(() =>
                    {
                        source.KillsSaved(steamId, kills);
                        RefreshSkins(steamId);
                    });
                }
                reply(result);
            });
        }

        // The panel's Store page, from the game thread: "store" reads, "store_do" buys, equips, unequips or sells. As with Skins,
        // only for the person signed in to the panel.
        public void Store(PanelCommand command, Action<PanelResult> reply, CancellationToken stop)
        {
            StoreData source = _sources.OfType<StoreData>().First();
            PluginDatabase? database;
            lock (_lock)
                database = _databases.GetValueOrDefault(source.Id);
            string steamId = command.AdminSteamId;
            if (!_config.Panel.PluginData || !_config.Panel.Store || database == null || !PanelPlugins.Loaded(source.Folder))
            {
                reply(PanelResult.Refused("The store isn't available on this server right now."));
                return;
            }
            if (!IsSteamId(steamId))
            {
                reply(PanelResult.Refused("Sign in to use the store."));
                return;
            }
            void Failed(Exception error)
            {
                // Logged without the connection string; the panel gets the reason only
                _logger.LogWarning("[Panel] {Plugin} failed: {Error}", source.Name, (error.InnerException ?? error).Message);
                reply(PanelResult.Refused($"Couldn't reach {source.Name}. The server's log says why."));
            }
            try
            {
                if (command.Name == "store")
                {
                    source.Read(database, steamId, reply, Failed, stop);
                    return;
                }
                PanelResult result = source.Do(steamId, command.Arg("action"), command.Arg("item"));
                if (result.Ok)
                    _logger.LogInformation("[Panel] {SteamId} {Plugin}: {Action} {Item}", steamId, source.Name, command.Arg("action"), command.Arg("item"));
                reply(result);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Failed(error);
            }
        }

        // On the game thread: the plugin's own console command, so its caches and its own logs stay right
        public PanelResult Moderate(PanelCommand command)
        {
            if (command.Arg("source") == PanelServerData.Id)
                return PanelServerData.Moderate(command, _logger);
            PluginDataSource? source = _sources.FirstOrDefault(s => s.Id == command.Arg("source"));
            if (source == null || !PanelPlugins.Loaded(source.Folder))
                return PanelResult.Refused("That plugin isn't loaded on this server.");
            PanelDataAction? action = source.Lists.FirstOrDefault(l => l.Id == command.Arg("list"))?.Actions.FirstOrDefault(a => a.Id == command.Arg("action"));
            if (action == null)
                return PanelResult.Refused("That action isn't offered for this list.");
            if (Check(command, action) is string problem)
                return PanelResult.Refused(problem);
            if (source.Refusal(command.Arg("list"), action.Id, command) is string refusal)
                return PanelResult.Refused(refusal);
            string? line = source.Command(command.Arg("list"), action.Id, command);
            if (line == null)
                return PanelResult.Refused("That action isn't offered for this list.");

            _logger.LogInformation("[Panel] {Admin} ({SteamId}) {Plugin}: {Line}", command.AdminName, command.AdminSteamId, source.Name, line);
            Server.ExecuteCommand(line);
            return PanelResult.Done($"{action.Label}: sent to {source.Name} ({line.Split(' ')[0]}). Check its list in a moment.");
        }

        // The same checks as the panel's, again: values go into a console line, so nothing may break out of it
        private static string? Check(PanelCommand command, PanelDataAction action)
        {
            foreach (string field in action.Fields)
            {
                string value = command.Arg(field);
                string? problem = field switch
                {
                    "steamid" => IsSteamId(value) ? null : "Enter a SteamID64 (17 digits, starting 7656119).",
                    "minutes" => IsWholeNumber(value, false, out int minutes) && minutes is >= 0 and <= 5256000 ? null : "Enter the length in minutes (0 is permanent).",
                    "reason" => CleanText(value, 128, true) ? null : "The reason can't have quotes, semicolons, backslashes or line breaks (128 characters at most).",
                    "group" => CleanText(value, 32, false) ? null : "Enter a group name without quotes or semicolons.",
                    "amount" => IsWholeNumber(value, true, out int amount) && amount is > -1000000 and < 1000000 && amount != 0 ? null : "Enter an amount other than 0.",
                    "name" => CleanText(value, 64, false) ? null : "Enter a name without quotes or semicolons (64 characters at most).",
                    "flags" => IsFlags(value) ? null : "Flags look like @css/ban @css/kick, or a #group; letters, digits, @ # / _ and spaces only.",
                    "immunity" => IsWholeNumber(value, false, out int immunity) && immunity is >= 0 and <= 100000 ? null : "Enter an immunity from 0 to 100000.",
                    _ => "That field isn't known."
                };
                if (problem != null)
                    return problem;
            }
            return null;
        }

        public static bool IsSteamId(string value) =>
            value.Length == 17 && value.StartsWith("7656119", StringComparison.Ordinal) && value.All(char.IsAsciiDigit);

        // SimpleAdmin flags and groups: "@css/ban,@css/kick" or "#moderator"
        public static bool IsFlags(string value) =>
            value.Trim().Length is > 0 and <= 256 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '@' or '#' or '/' or '_' or ',' or ' ' or '-');

        // Digits only (and a leading sign when allowed): the field goes into the console line as it came, so white space or a
        // line break around the number would end the command and start another
        public static bool IsWholeNumber(string value, bool signed, out int number) =>
            int.TryParse(value, signed ? System.Globalization.NumberStyles.AllowLeadingSign : System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out number);

        public static bool CleanText(string value, int max, bool allowEmpty) =>
            (allowEmpty || value.Trim().Length > 0) && value.Length <= max && !value.Any(c => c is '"' or ';' or '\\' || char.IsControl(c));
    }
}
