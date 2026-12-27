using System.Runtime.CompilerServices;
using System.Text.Json;
using GameModeManager.Api;
using GameModeManager.Common;
using GameModeManager.Integrations.GG1MapChooser;
using GameModeManager.Panel;
using GameModeManager.Rotation;
using GameModeManager.Tests.Support;
using GameModeManager.Votes;

namespace GameModeManager.Tests;

// What a map start forgets, the votes the panel offers, and menu rows with a note: the parts that run without a game server
public class RotationAndMenuTests
{
    // The map GG1MapChooser was asked for stayed known on the next map. A vote's winner that then failed to load was taken
    // for that change, so it stayed the next map and the rotation tried it again.
    [Fact]
    public void AMapStartForgetsTheMapAskedFor()
    {
        var state = (PluginState)RuntimeHelpers.GetUninitializedObject(typeof(PluginState));
        state.Game = (PluginState.GameController)RuntimeHelpers.GetUninitializedObject(typeof(PluginState.GameController));
        var manager = new ServerManager(state, null!, null!, null!, null!, null!);
        Hidden.SetField(manager, "_askedMap", "de_dust2");

        manager.OnMapStart("de_dust2");

        Assert.Null(Hidden.Field<string?>(manager, "_askedMap"));
    }

    // The game's clocks start again with each map, so a time from the last map looked like "just now", and the same map
    // announced again was left out
    [Fact]
    public void AMapStartForgetsWhenTheNextMapWasAnnounced()
    {
        var events = new GameModeEvents(null!);
        Hidden.SetField(events, "_lastNextMapTime", 1800f);
        events.OnMapStart("de_dust2");
        Assert.True(Hidden.Field<float>(events, "_lastNextMapTime") < -3);

        var announcer = new NextMapAnnouncer(null!, null!, null!, null!, null!);
        Hidden.SetField(announcer, "_announcedTick", 115200);
        announcer.OnMapStart("de_dust2");
        Assert.True(Hidden.Field<int>(announcer, "_announcedTick") < -64);
    }

    private static PanelVotes Votes(bool enabled = true, bool mapChooser = true, bool series = false, bool running = false, bool changing = false, bool nextPicked = false, bool warmup = false, int maps = 5) =>
        PanelReport.VotesNow(VoteService.Blocked(enabled, running, mapVote: false, series, changing, warmup), mapChooser, series, running, changing, nextPicked, maps);

    // Votes.Enabled is off on a new install, and it and AllowInWarmup are about players' yes/no votes: the random map vote is
    // GG1MapChooser's, which the in-game menus start without them
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void ARandomVoteDoesNotNeedPlayerVotes(bool enabled, bool warmup)
    {
        PanelVotes votes = Votes(enabled: enabled, warmup: warmup);
        Assert.False(votes.CanStart);
        Assert.NotNull(votes.Unavailable);
        Assert.True(votes.CanStartRandom);
        Assert.Null(votes.RandomUnavailable);
    }

    [Fact]
    public void BothVotesWaitForTheSameThings()
    {
        foreach (PanelVotes votes in new[] { Votes(series: true), Votes(running: true), Votes(changing: true) })
        {
            Assert.False(votes.CanStart);
            Assert.False(votes.CanStartRandom);
            Assert.NotNull(votes.RandomUnavailable);
            Assert.Equal(votes.Unavailable, votes.RandomUnavailable);
        }
    }

    // A yes/no vote changes the map or mode now, so the game starts one whatever comes next. Only GG1MapChooser's vote, on the
    // next map, has nothing left to decide.
    [Fact]
    public void APickedNextMapOnlyStopsTheRandomVote()
    {
        PanelVotes votes = Votes(nextPicked: true);
        Assert.True(votes.CanStart);
        Assert.Null(votes.Unavailable);
        Assert.False(votes.CanStartRandom);
        Assert.Equal("The next map is already picked.", votes.RandomUnavailable);
    }

    // Each reason the vote service has is a reason on the panel too, and each has its own text in game
    [Fact]
    public void ThePanelRefusesAVoteWhenTheGameDoes()
    {
        string?[] reasons =
        {
            VoteService.Blocked(false, false, false, false, false, false), VoteService.Blocked(true, true, false, false, false, false),
            VoteService.Blocked(true, false, true, false, false, false), VoteService.Blocked(true, false, false, true, false, false),
            VoteService.Blocked(true, false, false, false, true, false), VoteService.Blocked(true, false, false, false, false, true)
        };
        Assert.Equal(6, reasons.Distinct().Count());
        using JsonDocument texts = JsonDocument.Parse(File.ReadAllText(Path.Combine(Lang(), "en.json")));
        foreach (string? reason in reasons)
        {
            Assert.True(texts.RootElement.TryGetProperty(reason!, out _), reason);
            Assert.False(PanelReport.VotesNow(reason, mapChooser: true, series: false, running: false, changing: false, nextPicked: false, maps: 5).CanStart);
        }
        Assert.Null(VoteService.Blocked(true, false, false, false, false, false));
    }

    // The panel said "The next map is X." in the seconds before a map change, and the new map forgot it. The menus, the panel,
    // the API and the schedule all go through this.
    [Fact]
    public void NoNextMapAndNoVoteWhileTheMapChanges()
    {
        Assert.Null(MapChooserBridge.Blocked(available: true, series: false, vote: false, changing: false));
        Assert.Equal("general.validation.map-changing", MapChooserBridge.Blocked(true, false, false, changing: true));
        Assert.Equal("admin.vote-unavailable", MapChooserBridge.Blocked(true, false, vote: true, changing: true));
        Assert.Equal("vote.series", MapChooserBridge.Blocked(true, series: true, vote: true, changing: true));
        Assert.Equal("admin.no-map-chooser", MapChooserBridge.Blocked(false, true, true, true));
    }

    // From the countdown on, and while players are held for the change: a workshop map can take minutes to download
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheCountdownAndTheHoldAreAMapChange(bool countdown, bool held)
    {
        var state = (PluginState)RuntimeHelpers.GetUninitializedObject(typeof(PluginState));
        state.Game = (PluginState.GameController)RuntimeHelpers.GetUninitializedObject(typeof(PluginState.GameController));
        state.Game.CountdownRunning = countdown;
        state.Game.MapHeld = held;
        Assert.True(new MapChooserBridge(null!, null!, state, null!, null!).ChangeUnderWay);
    }

    [Fact]
    public void ARandomVoteNeedsGG1MapChooserAndTwoMaps()
    {
        foreach (PanelVotes votes in new[] { Votes(mapChooser: false), Votes(maps: 1) })
        {
            Assert.True(votes.CanStart);
            Assert.False(votes.CanStartRandom);
            Assert.NotNull(votes.RandomUnavailable);
        }
    }

    // A menu row shows 24 characters. With a note behind a long name, the note was what got cut off.
    [Theory]
    [InlineData("de_dust2", "de_dust2 · nominated")]
    [InlineData("de_inferno12", "de_inferno12 · nominated")]                // 24: just fits
    [InlineData("aim_deagle_practice", "aim_deagle_… · nominated")]
    [InlineData("Battle Royale Classic", "Battle Roya… · nominated")]
    public void ANoteBehindALongNameStillShows(string name, string row)
    {
        Assert.Equal(row, MenuActions.WithNote(name, "nominated"));
        Assert.True(row.Length <= 24);
    }

    [Fact]
    public void TheFirstNoteThatFitsIsUsed()
    {
        Assert.Equal("Casual · 4-10 players", MenuActions.WithNote("Casual", "4-10 players", "4-10"));
        Assert.Equal("Competitive · 4-10", MenuActions.WithNote("Competitive", "4-10 players", "4-10"));
    }

    // Every language's notes, behind a common map and behind each mode of a new install
    [Fact]
    public void NotesFitInEveryLanguage()
    {
        string[] files = Directory.GetFiles(Lang(), "*.json");
        Assert.Equal(13, files.Length);
        foreach (string file in files)
        {
            using JsonDocument texts = JsonDocument.Parse(File.ReadAllText(file));
            string Text(string key) => texts.RootElement.GetProperty(key).GetString()!;
            foreach (string key in new[] { "nominate.yours", "nominate.nominated", "nominate.unavailable" })
                Assert.Equal($"de_inferno · {Text(key)}", MenuActions.WithNote("de_inferno", Text(key)));
            foreach (string mode in new Config().GameModes.List.Select(mode => mode.Name))
                Assert.True(MenuActions.WithNote(mode, string.Format(Text("mode.players"), "10-20"), "10-20").Length <= 24, $"{Path.GetFileName(file)}: {mode}");
        }
    }

    private static string Lang()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "GameModeManager.sln")))
                return Path.Combine(folder.FullName, "src", "GameModeManager", "lang");
        throw new DirectoryNotFoundException("GameModeManager.sln isn't above " + AppContext.BaseDirectory);
    }
}
