// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using Microsoft.Extensions.Logging;
using GameModeManager.Integrations.K4System;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // What GameModeManager adds to cs2-store (the Store settings), with or without the web panel:
    // - credits for finished K4-System missions. K4 has no event for them, so its database is asked about the players who are
    //   here. Each paid mission is written down first, in the store's database, so no server pays it again.
    // - items marked "viponly" in cs2-store.json, which the store itself sells to anyone: bought in game by someone who isn't
    //   a VIP, they're taken back with a full refund.
    public class StoreCredits : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private ILogger<StoreCredits> _logger;
        private StringLocalizer _localizer;
        private Config _config = new();

        // Define class constructor
        public StoreCredits(StringLocalizer localizer, ILogger<StoreCredits> logger)
        {
            _logger = logger;
            _localizer = localizer;
        }

        // Define class properties
        private const string PaidTable = "gmm_mission_credits";
        private const int KeptDays = 30;   // Longer than K4 keeps its missions (14)
        private readonly K4SystemData _k4 = new();
        private PluginDatabase? _missions;
        private DateTime _readAt = DateTime.MinValue;
        private Plugin? _plugin;
        private CounterStrikeSharp.API.Modules.Timers.Timer? _timer;
        private object? _watched;
        private int _paying;
        private string _problem = "";
        private CancellationTokenSource _stop = new();
        private readonly HashSet<string> _usedUp = new();   // VIP-only items logged as used up when bought, once each

        // Used by one payment run at a time, off the game thread
        private readonly HashSet<string> _known = new();
        private string _ready = "", _since = "";

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;
            _stop = new CancellationTokenSource();
            Watch();
        }

        // Define on map start behavior
        // cs2-store may have been put on the server since
        public void OnMapStart(string mapName)
        {
            Watch();
        }

        // Called from Plugin.Unload
        public void Unload()
        {
            _stop.Cancel();
            if (_watched != null)
                StoreLink.OnPurchase(_watched, OnPurchase, false);
            _watched = null;
            _plugin = null;
        }

        // Define class methods
        // Every 30 s, once cs2-store is on the server (in plugins/ or plugins/disabled, or loaded): without it there's nothing to do
        private void Watch()
        {
            if (_timer == null && _plugin != null && PanelPlugins.Installed(StoreLink.Folder))
                _timer = _plugin.AddTimer(30, Tick, TimerFlags.REPEAT);
        }

        private void Tick()
        {
            try
            {
                object? api = StoreLink.Api();
                if (!ReferenceEquals(api, _watched))
                {
                    if (_watched != null)
                        StoreLink.OnPurchase(_watched, OnPurchase, false);
                    if (api != null)
                        StoreLink.OnPurchase(api, OnPurchase, true);
                    _watched = api;
                }
                if (api != null && _config.Store.MissionCredits.Enabled)
                    Pay(api);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Warn((error.InnerException ?? error).Message);
            }
        }

        // The store has taken the credits by now and adds the item right after this, so it goes back a moment later. The store
        // has no way to refuse a purchase first: an item used up when bought needs a category with the store's own "flag"
        private void OnPurchase(CCSPlayerController player, Dictionary<string, string> item)
        {
            if (!StoreData.IsVipOnly(item) || StoreData.IsVip(player, _config.Store.VipFlag))
                return;
            if (!item.TryGetValue("uniqueid", out string? id) || id.Length == 0)
                return;
            string name = item.TryGetValue("name", out string? named) && named.Trim('*') is { Length: > 0 } shown ? shown : id;
            string steamId = player.SteamID.ToString();
            _plugin?.AddTimer(1, () =>
            {
                try
                {
                    if (!player.IsValid || StoreLink.Api() is not { } api)
                        return;
                    int credits = StoreLink.Credits(api, player);
                    if (credits < 0)
                        return;
                    if (StoreLink.Items(api, player).FirstOrDefault(i => i.Id == id) is not { } owned)
                    {
                        // Used up when bought (health ...): nothing to take back, so the store has to stop selling it
                        if (_usedUp.Add(id))
                            _logger.LogWarning("[Store] {Item} is VIP-only but used up when bought, so a player who isn't a VIP keeps it. Put it in a category with the store's own \"flag\" (like \"@css/vip\"), which only those players see.", id);
                        return;
                    }
                    if (!StoreLink.Sell(api, player, item))
                    {
                        // Still theirs: at least it isn't in use, and the log says who has it
                        StoreLink.Unequip(api, player, item);
                        _logger.LogWarning("[Store] {SteamId} bought {Item}, which is VIP-only, and the store wouldn't take it back. Remove it with the store's own commands.", steamId, id);
                        return;
                    }
                    StoreLink.SetCredits(api, player, credits + owned.Price);   // All of it, where selling gives a part
                    player.PrintToChat(_localizer.LocalizeWithPrefix("store.vip-only", name));
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    Warn((error.InnerException ?? error).Message);
                }
            });
        }

        // On the game thread; the databases are read and written on a background task
        private void Pay(object api)
        {
            List<string> players = Utilities.GetPlayers()
                .Where(p => p.IsValid && !p.IsBot && p.Connected == PlayerConnectedState.Connected && StoreLink.Credits(api, p) >= 0)
                .Select(p => p.SteamID.ToString()).Where(PanelData.IsSteamId).ToList();
            if (players.Count == 0 || !PanelPlugins.Loaded(_k4.Folder))
                return;
            if (DateTime.UtcNow - _readAt > TimeSpan.FromMinutes(5))
            {
                _readAt = DateTime.UtcNow;
                (_missions, string? problem) = _k4.Connect();
                if (problem != null)
                    Warn(problem);
            }
            if (_missions is not { } missions || PluginDatabase.FromConnectionString(StoreLink.Database(api)) is not { } store || Interlocked.Exchange(ref _paying, 1) != 0)
                return;

            MissionCreditSettings amounts = _config.Store.MissionCredits;
            int[] credits = { amounts.Easy, amounts.Medium, amounts.Hard, amounts.Weekly };
            CancellationToken stop = _stop.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await PrepareAsync(store, stop);
                    // 0 rows: paid before, here or on another server
                    List<Payment> earned = await ClaimAsync(await _k4.FinishedAsync(missions, players, _since, stop), credits, _known, async row =>
                        await store.ExecuteAsync($"INSERT IGNORE INTO {PaidTable} (steam_id, day, slot, mission_id, credits) VALUES (@steamid, @day, @slot, @mission, @credits)", row, stop) > 0);
                    if (earned.Count > 0)
                        Server.NextFrame(() => Give(store, earned));
                    _problem = "";
                }
                catch (OperationCanceledException) { }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    Warn(error.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _paying, 0);
                }
            });
        }

        internal sealed record Payment(string SteamId, string Key, int Credits, Dictionary<string, object?> Row);

        // Off the game thread. The finished missions to pay now, each one once whatever the runs or servers: claim writes one
        // down in the paid list first (the store's INSERT IGNORE) and says whether this run got it. Known holds the ones this
        // server found paid already, so they aren't asked about again. A payment that can't be given is taken off the list
        // again (Give), so it's claimed and paid on a later run
        internal static async Task<List<Payment>> ClaimAsync(IEnumerable<K4SystemData.Finished> finished, int[] credits, HashSet<string> known,
            Func<Dictionary<string, object?>, Task<bool>> claim)
        {
            var earned = new List<Payment>();
            foreach (K4SystemData.Finished mission in finished)
            {
                string key = $"{mission.SteamId}|{mission.Day}|{mission.Slot}|{mission.Id}";
                int amount = mission.Slot >= 0 && mission.Slot < credits.Length ? credits[mission.Slot] : 0;
                if (amount <= 0 || known.Contains(key))
                    continue;
                var row = new Dictionary<string, object?> { ["@steamid"] = mission.SteamId, ["@day"] = mission.Day, ["@slot"] = mission.Slot, ["@mission"] = mission.Id, ["@credits"] = amount };
                if (await claim(row))
                    earned.Add(new Payment(mission.SteamId, key, amount, row));
                else
                    known.Add(key);
            }
            return earned;
        }

        // On the game thread. Someone who left in the meantime is paid when they're back
        private void Give(PluginDatabase store, List<Payment> earned)
        {
            object? api = StoreLink.Api();
            var missed = new List<Payment>();
            foreach (var group in earned.GroupBy(p => p.SteamId))
            {
                int total = group.Sum(p => p.Credits);
                if (api == null || StoreData.Player(group.Key) is not { } player || StoreLink.Give(api, player, total) < 0)
                {
                    missed.AddRange(group);
                    continue;
                }
                _logger.LogInformation("[Store] {SteamId}: {Credits} credits for {Missions} missions", group.Key, total, group.Count());
                player.PrintToChat(_localizer.LocalizeWithPrefix("store.mission-credits", group.Count(), total));
            }
            if (missed.Count > 0)
                _ = Task.Run(async () =>
                {
                    try
                    {
                        foreach (Payment payment in missed)
                            await store.ExecuteAsync($"DELETE FROM {PaidTable} WHERE steam_id = @steamid AND day = @day AND slot = @slot AND mission_id = @mission", payment.Row, CancellationToken.None);
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        Warn(error.Message);
                    }
                });
        }

        // The list of paid missions, made the first time. Its "start" row is the day it was: missions finished before aren't paid
        private async Task PrepareAsync(PluginDatabase store, CancellationToken stop)
        {
            if (_ready == store.ConnectionString)
                return;
            _known.Clear();
            string today = _k4.Today();
            var day = new Dictionary<string, object?> { ["@today"] = today, ["@old"] = K4SystemData.Before(today, KeptDays) };
            await store.ExecuteAsync($"CREATE TABLE IF NOT EXISTS {PaidTable} (steam_id VARCHAR(20) NOT NULL, day CHAR(10) NOT NULL, slot TINYINT NOT NULL, mission_id VARCHAR(100) NOT NULL, " +
                "credits INT NOT NULL, PRIMARY KEY (steam_id, day, slot, mission_id))", new(), stop);
            await store.ExecuteAsync($"INSERT INTO {PaidTable} (steam_id, day, slot, mission_id, credits) SELECT 'start', @today, 0, '', 0 FROM DUAL " +
                $"WHERE NOT EXISTS (SELECT 1 FROM (SELECT steam_id FROM {PaidTable} WHERE steam_id = 'start') s)", day, stop);
            await store.ExecuteAsync($"DELETE FROM {PaidTable} WHERE day < @old AND steam_id <> 'start'", day, stop);
            var (rows, _) = await store.PageAsync($"SELECT MIN(day) AS day FROM {PaidTable} WHERE steam_id = 'start' LIMIT @limit OFFSET @offset", null, new(), 1, 1, (_, value) => value?.ToString(), stop);
            _since = rows.FirstOrDefault()?["day"] ?? today;
            _ready = store.ConnectionString;
        }

        // Once for each new problem, not every half minute
        private void Warn(string problem)
        {
            if (_problem == problem)
                return;
            _problem = problem;
            _logger.LogWarning("[Store] {Problem}", problem);
        }
    }
}
