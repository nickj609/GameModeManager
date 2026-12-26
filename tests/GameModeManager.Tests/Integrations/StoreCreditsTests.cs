using GameModeManager.Integrations.K4System;
using GameModeManager.Integrations.Store;

namespace GameModeManager.Tests.Integrations;

// Mission credits are paid once per finished mission, whatever the number of runs or servers: each is written down in the
// store's paid list first, and only the run that wrote it pays. A payment that couldn't be given is taken off the list again
public class StoreCreditsTests
{
    private static readonly int[] Credits = { 50, 100, 200, 500 };   // Easy, medium, hard, weekly

    // The store's gmm_mission_credits table, by its primary key, as INSERT IGNORE and DELETE use it
    private sealed class PaidList
    {
        public HashSet<string> Rows { get; } = new();

        public Task<bool> Claim(Dictionary<string, object?> row) => Task.FromResult(Rows.Add(Key(row)));

        public void Release(StoreCredits.Payment payment) => Rows.Remove(Key(payment.Row));

        private static string Key(Dictionary<string, object?> row) => $"{row["@steamid"]}|{row["@day"]}|{row["@slot"]}|{row["@mission"]}";
    }

    private static K4SystemData.Finished Mission(string steamId, int slot, string id = "kills", string day = "2026-12-24") => new(steamId, slot, id, day);

    [Fact]
    public async Task PaysEachMissionOnce()
    {
        var table = new PaidList();
        var known = new HashSet<string>();
        var finished = new[] { Mission("1", 0), Mission("1", 2, "headshots"), Mission("2", 3, "wins", "2026-12-21") };

        List<StoreCredits.Payment> first = await StoreCredits.ClaimAsync(finished, Credits, known, table.Claim);
        Assert.Equal(new[] { ("1", 50), ("1", 200), ("2", 500) }, first.Select(p => (p.SteamId, p.Credits)));

        // The next run finds them paid, and doesn't ask again after that
        Assert.Empty(await StoreCredits.ClaimAsync(finished, Credits, known, table.Claim));
        Assert.Equal(3, known.Count);
        Assert.Empty(await StoreCredits.ClaimAsync(finished, Credits, known, _ => throw new InvalidOperationException("asked again")));

        // Another server sharing the store's database pays none of them either
        Assert.Empty(await StoreCredits.ClaimAsync(finished, Credits, new HashSet<string>(), table.Claim));
    }

    [Fact]
    public async Task PaysAMissionListedTwiceOnce()
    {
        var table = new PaidList();
        var earned = await StoreCredits.ClaimAsync(new[] { Mission("1", 1), Mission("1", 1) }, Credits, new HashSet<string>(), table.Claim);
        Assert.Equal(100, Assert.Single(earned).Credits);
    }

    // A slot K4 doesn't have, or a difficulty set to pay nothing, isn't written down: nothing to pay
    [Fact]
    public async Task SkipsMissionsThatPayNothing()
    {
        var table = new PaidList();
        int[] noEasy = { 0, 100, 200, 500 };
        var earned = await StoreCredits.ClaimAsync(new[] { Mission("1", 0), Mission("1", -1), Mission("1", 4) }, noEasy, new HashSet<string>(), table.Claim);
        Assert.Empty(earned);
        Assert.Empty(table.Rows);
    }

    // The player left before the credits could be given: taken off the list, the mission is paid on a later run
    [Fact]
    public async Task PaysAMissedPaymentLater()
    {
        var table = new PaidList();
        var known = new HashSet<string>();
        var finished = new[] { Mission("1", 2) };

        StoreCredits.Payment missed = Assert.Single(await StoreCredits.ClaimAsync(finished, Credits, known, table.Claim));
        table.Release(missed);

        StoreCredits.Payment paid = Assert.Single(await StoreCredits.ClaimAsync(finished, Credits, known, table.Claim));
        Assert.Equal(missed.Key, paid.Key);
        Assert.Empty(await StoreCredits.ClaimAsync(finished, Credits, known, table.Claim));
    }

    // The database drops out on the third mission: the first two are written down as paid, so they're paid now. Dropped with
    // the run, they'd count as paid for good
    [Fact]
    public async Task PaysWhatItClaimedBeforeAnError()
    {
        var table = new PaidList();
        var known = new HashSet<string>();
        var finished = new[] { Mission("1", 0), Mission("1", 1), Mission("2", 2) };
        int asked = 0;

        var earned = await StoreCredits.ClaimAsync(finished, Credits, known, row => ++asked == 3 ? throw new TimeoutException() : table.Claim(row));
        Assert.Equal(new[] { 50, 100 }, earned.Select(p => p.Credits));
        Assert.Equal(200, Assert.Single(await StoreCredits.ClaimAsync(finished, Credits, known, table.Claim)).Credits);

        // With nothing claimed there's nothing to save, and the error is logged
        await Assert.ThrowsAsync<TimeoutException>(() => StoreCredits.ClaimAsync(new[] { Mission("3", 0) }, Credits, known, _ => throw new TimeoutException()));
    }

    // The days mission credits were on, as every run writes them down, and the paid list: what the store's database holds
    private sealed class StoreDatabase
    {
        private readonly PaidList _paid = new();
        private readonly HashSet<(string Day, int Slot)> _on = new();

        // One run of a server that has them on since its load; what it pays, however many servers or loads came before
        public async Task<int[]> Run(string loaded, string today, int[] credits, params K4SystemData.Finished[] finished)
        {
            foreach (var on in StoreCredits.DaysOn(loaded, today, credits))
                _on.Add((on.Day, on.Slot));
            return (await StoreCredits.ClaimAsync(StoreCredits.Due(finished, _on), credits, new HashSet<string>(), _paid.Claim)).Select(p => p.Credits).ToArray();
        }
    }

    private static K4SystemData.Finished[] EasyOnDays(int from, int to) =>
        Enumerable.Range(from, to - from + 1).Select(day => Mission("1", 0, day: $"2026-12-{day:00}")).ToArray();

    // On from the 10th to the 12th, off for a week, on again on the 20th: the week between isn't paid, then or later
    [Fact]
    public async Task LeavesOutMissionsFinishedWhileTheyWereOff()
    {
        var store = new StoreDatabase();
        Assert.Equal(new[] { 50, 50, 50 }, await store.Run("2026-12-10", "2026-12-12", Credits, EasyOnDays(8, 12)));   // Not those from before the first time
        Assert.Equal(new[] { 50 }, await store.Run("2026-12-20", "2026-12-20", Credits, EasyOnDays(8, 20)));
        Assert.Empty(await store.Run("2026-12-20", "2026-12-20", Credits, EasyOnDays(8, 20)));
        Assert.Equal(new[] { 50 }, await store.Run("2026-12-20", "2026-12-21", Credits, EasyOnDays(8, 21)));
    }

    // Finished while they were on by someone who left before the next run: still theirs when they're back, once
    [Fact]
    public async Task KeepsWhatWasEarnedBeforeTheyWereTurnedOff()
    {
        var store = new StoreDatabase();
        Assert.Empty(await store.Run("2026-12-10", "2026-12-12", Credits));
        var back = new[] { Mission("1", 2, day: "2026-12-12"), Mission("1", 2, day: "2026-12-13") };
        Assert.Equal(new[] { 200 }, await store.Run("2026-12-20", "2026-12-20", Credits, back));
        Assert.Empty(await store.Run("2026-12-20", "2026-12-20", Credits, back));
    }

    // An amount of 0 is off for that difficulty: raised later, its old missions aren't paid, and the others go on as they were
    [Fact]
    public async Task AnAmountRaisedFromZeroCountsFromThatDay()
    {
        var store = new StoreDatabase();
        var finished = new[] { Mission("1", 0, day: "2026-12-10"), Mission("1", 1, day: "2026-12-10"), Mission("1", 0, day: "2026-12-12") };
        Assert.Equal(new[] { 100 }, await store.Run("2026-12-10", "2026-12-10", new[] { 0, 100, 200, 500 }, finished[..2]));
        Assert.Equal(new[] { 50 }, await store.Run("2026-12-12", "2026-12-12", Credits, finished));
    }

    // K4 keeps a weekly mission under its Monday (the 7th), whenever it was finished: one day on in its week is enough
    [Theory]
    [InlineData("2026-12-06", false)]
    [InlineData("2026-12-07", true)]
    [InlineData("2026-12-13", true)]
    [InlineData("2026-12-14", false)]
    public async Task AWeeklyMissionCountsWhenTheyWereOnInItsWeek(string on, bool paid) =>
        Assert.Equal(paid ? new[] { 500 } : Array.Empty<int>(), await new StoreDatabase().Run(on, on, Credits, Mission("1", 3, day: "2026-12-07")));

    // Another server that shares the store had them on all along: turning them on here takes nothing from its players
    [Fact]
    public async Task OneServersDaysCountOnTheOthers()
    {
        var store = new StoreDatabase();
        Assert.Empty(await store.Run("2026-12-01", "2026-12-15", Credits));
        Assert.Equal(new[] { 50, 50 }, await store.Run("2026-12-15", "2026-12-15", Credits, EasyOnDays(14, 15)));
        Assert.Empty(await store.Run("2026-12-01", "2026-12-15", Credits, EasyOnDays(14, 15)));
    }

    // Written down in one statement, 30 days at most (K4 keeps 14), over the end of a month too
    [Fact]
    public void WritesDownTheDaysSinceTheLoad()
    {
        var days = StoreCredits.DaysOn("2026-11-29", "2026-12-02", new[] { 50, 0, 0, 500 });
        Assert.Equal(new[] { "2026-11-29", "2026-11-30", "2026-12-01", "2026-12-02" }, days.Select(d => d.Day).Distinct());
        Assert.Equal(new[] { (0, 50), (3, 500) }, days.Take(2).Select(d => (d.Slot, d.Credits)));
        Assert.Equal("2026-11-26", StoreCredits.DaysOn("2025-01-01", "2026-12-26", Credits)[0].Day);

        var (sql, parameters) = Assert.Single(StoreCredits.OnWrites(days.Take(2).ToList()));
        Assert.Equal("INSERT IGNORE INTO gmm_mission_credits (steam_id, day, slot, mission_id, credits) VALUES ('on', @d0, @s0, '', @c0), ('on', @d1, @s1, '', @c1)", sql);
        Assert.Equal(new object[] { "2026-11-29", 0, 50, "2026-11-29", 3, 500 }, parameters.Values);
        Assert.Empty(StoreCredits.OnWrites(StoreCredits.DaysOn("2026-12-01", "2026-12-02", new[] { 0, 0, 0, 0 })));
    }
}
