using GameModeManager.Actions;
using GameModeManager.Panel;

namespace GameModeManager.Tests;

// The parts of the game-thread performance work that run without a server: they must give what they gave before
public class PerfTests
{
    // Define round backup tests
    [Theory]
    [InlineData("backup", "%prefix%_round%round%.txt", "backup_round07.txt", "07")]
    [InlineData("backup", "%prefix%_round%round%.txt", "BACKUP_ROUND12.TXT", "12")]
    [InlineData("match", "%prefix%_%date%_%map%_round%round%.txt", "match_20261220_de_dust2_round3.txt", "3")]
    public void BackupFileNameFindsTheRound(string prefix, string pattern, string file, string round)
    {
        var match = RoundBackups.FileName(prefix, pattern).Match(file);

        Assert.True(match.Success);
        Assert.Equal(round, match.Groups["round"].Value);
    }

    [Theory]
    [InlineData("backup", "%prefix%_round%round%.txt", "other_round07.txt")]
    [InlineData("backup", "%prefix%_round%round%.txt", "backup_round07.txt.old")]
    [InlineData("backup", "%prefix%_round%round%.txt", "backup_roundxx.txt")]
    [InlineData("back.up", "%prefix%_round%round%.txt", "backXup_round07.txt")]   // The prefix is text, not a pattern
    public void BackupFileNameSkipsOtherFiles(string prefix, string pattern, string file)
    {
        Assert.DoesNotMatch(RoundBackups.FileName(prefix, pattern), file);
    }

    private static readonly DateTime MapStart = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void BackupsCountBackFromTheNewest()
    {
        var files = new[]
        {
            ("backup_round00.txt", "00", MapStart.AddMinutes(1)),
            ("backup_round02.txt", "02", MapStart.AddMinutes(5)),
            ("backup_round01.txt", "01", MapStart.AddMinutes(3)),
            ("backup_round03.txt", "03", MapStart.AddMinutes(-30))   // The last map's
        };

        List<RoundBackups.Backup> backups = RoundBackups.Pick(files, MapStart, () => 3);

        Assert.Equal(new[] { 3, 2, 1 }, backups.Select(b => b.Round));
        Assert.Equal(new[] { "backup_round02.txt", "backup_round01.txt", "backup_round00.txt" }, backups.Select(b => b.File));
    }

    [Fact]
    public void ReplayedRoundUsesItsNewestFile()
    {
        var files = new[]
        {
            ("match_1200_round04.txt", "04", MapStart.AddMinutes(10)),
            ("match_1215_round04.txt", "04", MapStart.AddMinutes(25)),
            ("match_1205_round03.txt", "03", MapStart.AddMinutes(5))
        };

        List<RoundBackups.Backup> backups = RoundBackups.Pick(files, MapStart, () => 5);

        Assert.Equal(new[] { (5, "match_1215_round04.txt"), (4, "match_1205_round03.txt") }, backups.Select(b => (b.Round, b.File)));
    }

    [Fact]
    public void RoundsBeforeTheFirstAreLeftOut()
    {
        var files = Enumerable.Range(0, 5).Select(i => ($"backup_round{i:00}.txt", $"{i:00}", MapStart.AddMinutes(i)));

        List<RoundBackups.Backup> backups = RoundBackups.Pick(files, MapStart, () => 2);

        Assert.Equal(new[] { 2, 1 }, backups.Select(b => b.Round));
    }

    [Fact]
    public void NoBackupsFromThisMapReadsNoGameRules()
    {
        var files = new[] { ("backup_round01.txt", "01", MapStart.AddSeconds(-1)) };

        Assert.Empty(RoundBackups.Pick(files, MapStart, () => throw new InvalidOperationException("The game rules were read")));
    }

    // Define plugin list tests
    [Fact]
    public void PluginFoldersNeedTheirDll()
    {
        string root = Directory.CreateTempSubdirectory("gmm-plugins-").FullName;
        try
        {
            Plugin(root, "Alpha", true);
            Plugin(root, "Beta", false);                          // No Beta.dll: not a plugin
            Plugin(root, "disabled", false);                      // CounterStrikeSharp's parking place, not a plugin
            Plugin(Path.Combine(root, "disabled"), "MatchZy", true);
            Plugin(Path.Combine(root, "disabled"), "Gamma", false);

            PanelPlugins.Listing listing = PanelPlugins.Scan(root);

            Assert.Equal(new[] { "Alpha" }, listing.Plugins);
            Assert.Equal(new[] { "MatchZy" }, listing.Disabled);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void PluginScanOfAMissingFolderIsEmpty()
    {
        PanelPlugins.Listing listing = PanelPlugins.Scan(Path.Combine(Path.GetTempPath(), "gmm-no-such-folder-" + Guid.NewGuid()));

        Assert.Empty(listing.Plugins);
        Assert.Empty(listing.Disabled);
    }

    [Fact]
    public void UnloadedPluginsAreAddedOnce()
    {
        var plugins = new List<PanelPlugin> { new() { Name = "GameModeManager", State = "loaded" }, new() { Name = "Store", State = "unloaded" } };
        var listing = new PanelPlugins.Listing(new() { "GameModeManager", "store", "Alpha" }, new() { "alpha", "MatchZy" }, DateTime.UtcNow);

        PanelPlugins.AddUnloaded(plugins, listing);

        Assert.Equal(new[] { ("GameModeManager", "loaded"), ("Store", "unloaded"), ("Alpha", "notloaded"), ("MatchZy", "disabled") },
            plugins.Select(p => (p.Name, p.State)));
    }

    private static void Plugin(string root, string name, bool withDll)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        if (withDll)
            File.WriteAllBytes(Path.Combine(folder, name + ".dll"), Array.Empty<byte>());
    }

    // Define status tests
    [Fact]
    public void AssemblyNamesIncludeLoadedOnes()
    {
        HashSet<string> names = PanelReport.AssemblyNames();

        Assert.Contains("GameModeManager", names);
        Assert.DoesNotContain("PMM_GG1MapChooser", names);
    }

    [Fact]
    public void StatusFinishingAfterANewerOneIsDropped()
    {
        var order = new PanelStatusOrder();
        long older = order.Next(), newer = order.Next();
        var sent = new List<long>();

        Assert.True(order.Send(newer, () => sent.Add(newer)));
        Assert.False(order.Send(older, () => sent.Add(older)));
        Assert.Equal(new[] { newer }, sent);
    }

    [Fact]
    public void StatusesFinishingInOrderAreAllSent()
    {
        var order = new PanelStatusOrder();
        var sent = new List<long>();

        for (int i = 0; i < 5; i++)
        {
            long number = order.Next();
            Assert.True(order.Send(number, () => sent.Add(number)));
        }
        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, sent);
    }

    [Fact]
    public void StatusesFinishingTogetherGoOutOldestFirst()
    {
        var order = new PanelStatusOrder();
        List<long> numbers = Enumerable.Range(0, 2000).Select(_ => order.Next()).ToList();
        var sent = new List<long>();   // Added to inside Send's lock

        Parallel.ForEach(numbers.OrderBy(_ => Random.Shared.Next()), number => order.Send(number, () => sent.Add(number)));

        Assert.Equal(sent.OrderBy(n => n), sent);
        Assert.Equal(numbers[^1], sent[^1]);   // The newest always goes out
    }
}
