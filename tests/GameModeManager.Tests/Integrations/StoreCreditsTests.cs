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
}
