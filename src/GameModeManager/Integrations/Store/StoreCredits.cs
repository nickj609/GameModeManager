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
        private readonly List<(string SteamId, Dictionary<string, string> Item, string Name)> _toRefund = new();   // Bought by someone who left before the refund
        private readonly HashSet<string> _usedUp = new();   // VIP-only items logged as used up when bought, once each

        // Used by one payment run at a time, off the game thread
        private readonly HashSet<string> _known = new();
        private string _store = "", _day = "";                      // The store's database, and the last day written down there as on
        private HashSet<(string Day, int Slot)> _on = new();
        private DateTime _loadedAt = DateTime.UtcNow;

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
            _loadedAt = DateTime.UtcNow;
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
            if (_timer != null || _plugin == null || !PanelPlugins.Installed(StoreLink.Folder))
                return;
            _timer = _plugin.AddTimer(30, Tick, TimerFlags.REPEAT);
            // Purchases are watched from the start (all plugins have loaded by then), not only from the first tick
            _plugin.AddTimer(1, () => Attach());
        }

        // Watches the store's purchases: the copy that's loaded now. Its API, or null when it isn't
        private object? Attach()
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
                return api;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Warn((error.InnerException ?? error).Message);
                return null;
            }
        }

        private void Tick()
        {
            try
            {
                object? api = Attach();
                if (api != null)
                    RefundReturning(api);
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
                    // Gone already, or the store hasn't their credits: taken back when they return
                    if (!player.IsValid || StoreLink.Api() is not { } api || !Refund(api, player, item, name))
                        _toRefund.Add((steamId, item, name));
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    Warn((error.InnerException ?? error).Message);
                }
            });
        }

        // Every 30 s, for those who left within a second of buying
        private void RefundReturning(object api)
        {
            foreach (var bought in _toRefund.ToList())
            {
                if (StoreData.Player(bought.SteamId) is not { } player || StoreLink.Credits(api, player) < 0)
                    continue;
                _toRefund.Remove(bought);   // First: one that fails isn't tried for ever
                Refund(api, player, bought.Item, bought.Name);
            }
        }

        // Takes a VIP-only item back from someone who isn't a VIP. False when the store hasn't loaded the player.
        private bool Refund(object api, CCSPlayerController player, Dictionary<string, string> item, string name)
        {
            string id = item["uniqueid"];
            int credits = StoreLink.Credits(api, player);
            if (credits < 0)
                return false;
            if (StoreLink.Items(api, player).FirstOrDefault(i => i.Id == id) is not { } owned)
            {
                // Used up when bought (health ...): nothing to take back, so the store has to stop selling it
                if (_usedUp.Add(id))
                    _logger.LogWarning("[Store] {Item} is VIP-only but used up when bought, so a player who isn't a VIP keeps it. Put it in a category with the store's own \"flag\" (like \"@css/vip\"), which only those players see.", id);
                return true;
            }
            if (!StoreLink.Sell(api, player, item))
            {
                // Still theirs: at least it isn't in use, and the log says who has it
                StoreLink.Unequip(api, player, item);
                _logger.LogWarning("[Store] {SteamId} bought {Item}, which is VIP-only, and the store wouldn't take it back. Remove it with the store's own commands.", player.SteamID, id);
                return true;
            }
            StoreLink.SetCredits(api, player, credits + owned.Price);   // All of it, where selling gives a part
            player.PrintToChat(_localizer.LocalizeWithPrefix("store.vip-only", name));
            return true;
        }

        // On the game thread; the databases are read and written on a background task
        private void Pay(object api)
        {
            List<string> players = Utilities.GetPlayers()
                .Where(p => p.IsValid && !p.IsBot && p.Connected == PlayerConnectedState.Connected && StoreLink.Credits(api, p) >= 0)
                .Select(p => p.SteamID.ToString()).Where(PanelData.IsSteamId).ToList();
            // With nobody here too, so the day is written down as on
            if (!PanelPlugins.Loaded(_k4.Folder))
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
                    await PrepareAsync(store, credits, stop);
                    var finished = await _k4.FinishedAsync(missions, players, _on.Select(o => o.Day).Min(StringComparer.Ordinal) ?? _day, stop);
                    // 0 rows: paid before, here or on another server
                    List<Payment> earned = await ClaimAsync(Due(finished, _on), credits, _known, async row =>
                        await store.ExecuteAsync($"INSERT IGNORE INTO {PaidTable} (steam_id, day, slot, mission_id, credits) VALUES (@steamid, @day, @slot, @mission, @credits)", row, stop) > 0);
                    if (stop.IsCancellationRequested)
                        await ReleaseAsync(store, earned);   // The plugin unloaded meanwhile: the next load pays them
                    else if (earned.Count > 0)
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
        // again (Give), so it's claimed and paid on a later run. When a claim fails half-way (the database, or an unload), the
        // ones already written down are still returned: left there unpaid, they'd count as paid for good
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
                bool claimed;
                try
                {
                    claimed = await claim(row);
                }
                catch (Exception error) when (earned.Count > 0 && error is not OutOfMemoryException)
                {
                    break;   // The next run asks for the rest, and reports the error if it's still there
                }
                if (claimed)
                    earned.Add(new Payment(mission.SteamId, key, amount, row));
                else
                    known.Add(key);
            }
            return earned;
        }

        // On the game thread. Someone who left in the meantime is paid when they're back
        private void Give(PluginDatabase store, List<Payment> earned)
        {
            object? api = null;
            var missed = new List<Payment>();
            foreach (var group in earned.GroupBy(p => p.SteamId))
            {
                int total = group.Sum(p => p.Credits);
                CCSPlayerController? player = null;
                int before = -1;
                try
                {
                    // Unloaded since: the next load pays them
                    api ??= _stop.IsCancellationRequested ? null : StoreLink.Api();
                    player = StoreData.Player(group.Key);
                    if (api == null || player == null || (before = StoreLink.Credits(api, player)) < 0 || StoreLink.Give(api, player, total) < 0)
                    {
                        missed.AddRange(group);
                        continue;
                    }
                    _logger.LogInformation("[Store] {SteamId}: {Credits} credits for {Missions} missions", group.Key, total, group.Count());
                    player.PrintToChat(_localizer.LocalizeWithPrefix("store.mission-credits", group.Count(), total));
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // The store failed for this one: the others are still paid. Paid again later only if nothing was added
                    Warn((error.InnerException ?? error).Message);
                    if (before < 0 || !Added(api, player, before))
                        missed.AddRange(group);
                }
            }
            if (missed.Count > 0)
                _ = Task.Run(() => ReleaseAsync(store, missed));
        }

        // Whether the player has more credits than before. True when it can't be told: underpaid rather than paid twice
        private static bool Added(object? api, CCSPlayerController? player, int before)
        {
            try
            {
                return api == null || player == null || StoreLink.Credits(api, player) > before;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                return true;
            }
        }

        // Off the game thread. Off the paid list again, so a later run pays them
        private async Task ReleaseAsync(PluginDatabase store, List<Payment> payments)
        {
            try
            {
                foreach (Payment payment in payments)
                    await store.ExecuteAsync($"DELETE FROM {PaidTable} WHERE steam_id = @steamid AND day = @day AND slot = @slot AND mission_id = @mission", payment.Row, CancellationToken.None);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Warn(error.Message);
            }
        }

        // The list of paid missions, made the first time. The days mission credits are on are in it too, once a day by every server
        // that has them on: missions finished while they were off aren't paid when they're turned on again (Due)
        private async Task PrepareAsync(PluginDatabase store, int[] credits, CancellationToken stop)
        {
            string today = _k4.Today();
            if (_store == store.ConnectionString && _day == today)
                return;
            if (_store != store.ConnectionString)
            {
                _known.Clear();
                await store.ExecuteAsync($"CREATE TABLE IF NOT EXISTS {PaidTable} (steam_id VARCHAR(20) NOT NULL, day CHAR(10) NOT NULL, slot TINYINT NOT NULL, mission_id VARCHAR(100) NOT NULL, " +
                    "credits INT NOT NULL, PRIMARY KEY (steam_id, day, slot, mission_id))", new(), stop);
            }
            // Before 2.7.0 there was only a "start" row, the day they were first turned on: taken as on ever since, once. It stays,
            // marked as done, for a server that still has the older version
            var (rows, _) = await store.PageAsync($"SELECT MIN(day) AS day FROM {PaidTable} WHERE steam_id = 'start' AND credits = 0 LIMIT @limit OFFSET @offset", null, new(), 1, 1, (_, value) => value?.ToString(), stop);
            string? start = rows.FirstOrDefault()?["day"];
            // On since this load, so also the days that couldn't be written down (the database was away, an empty server slept)
            string since = _store == store.ConnectionString ? _day : _k4.DayOf(_loadedAt);
            var writes = OnWrites(DaysOn(start != null && string.CompareOrdinal(start, since) < 0 ? start : since, today, credits));
            if (start != null)
                writes.Add(($"UPDATE {PaidTable} SET credits = 1 WHERE steam_id = 'start'", new()));
            if (writes.Count > 0)
                await store.WriteAsync(writes, stop);
            await store.ExecuteAsync($"DELETE FROM {PaidTable} WHERE day < @old AND steam_id <> 'start'", new() { ["@old"] = K4SystemData.Before(today, KeptDays) }, stop);
            (rows, _) = await store.PageAsync($"SELECT day, slot FROM {PaidTable} WHERE steam_id = 'on' LIMIT @limit OFFSET @offset", null, new(), 1, 1000,
                (_, value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), stop);
            _on = rows.Select(r => (r["day"]!, int.Parse(r["slot"]!))).ToHashSet();
            (_store, _day) = (store.ConnectionString, today);
        }

        // Every day from one to another (30 at most), for each difficulty that gives credits: an amount of 0 is off too
        internal static List<(string Day, int Slot, int Credits)> DaysOn(string from, string to, int[] credits)
        {
            string first = K4SystemData.Before(to, KeptDays);
            if (string.CompareOrdinal(from, first) < 0)
                from = first;
            var days = new List<(string, int, int)>();
            for (string day = from; string.CompareOrdinal(day, to) <= 0; day = K4SystemData.Before(day, -1))
                days.AddRange(credits.Select((amount, slot) => (day, slot, amount)).Where(d => d.amount > 0));
            return days;
        }

        // One statement, however many days: a slow database gets one round trip
        internal static List<(string Sql, Dictionary<string, object?> Parameters)> OnWrites(List<(string Day, int Slot, int Credits)> days)
        {
            var writes = new List<(string, Dictionary<string, object?>)>();
            if (days.Count == 0)
                return writes;
            var parameters = new Dictionary<string, object?>();
            for (int i = 0; i < days.Count; i++)
                (parameters[$"@d{i}"], parameters[$"@s{i}"], parameters[$"@c{i}"]) = days[i];
            writes.Add(($"INSERT IGNORE INTO {PaidTable} (steam_id, day, slot, mission_id, credits) VALUES " +
                string.Join(", ", days.Select((_, i) => $"('on', @d{i}, @s{i}, '', @c{i})")), parameters));
            return writes;
        }

        // The finished missions to pay: those of a day their difficulty gave credits. K4 keeps a mission's day and not when it was
        // finished, and for a weekly one only its week (the Monday), so any day of that week will do
        internal static List<K4SystemData.Finished> Due(IEnumerable<K4SystemData.Finished> finished, HashSet<(string Day, int Slot)> on) =>
            finished.Where(m => Enumerable.Range(0, m.Slot == K4SystemData.WeeklySlot ? 7 : 1).Any(d => on.Contains((K4SystemData.Before(m.Day, -d), m.Slot)))).ToList();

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
