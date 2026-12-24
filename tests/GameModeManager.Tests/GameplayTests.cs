using System.Globalization;
using CounterStrikeSharp.API.Core.Translations;
using GameModeManager.Common;
using GameModeManager.Rotation;

namespace GameModeManager.Tests;

// Fixes from the 2026-12-24 review to chat, schedules, the time limit, settings and the config: the parts that run without
// a game server
public class GameplayTests
{
    // Everyone's chat line is in their own language, and so is an argument that is itself localized, like a vote's title
    [Fact]
    public void LocalizedArgumentsAreInEachPlayersLanguage()
    {
        Func<string> title = () => CultureInfo.CurrentUICulture.Name;
        foreach (string language in new[] { "ru", "de" })
        {
            using (new WithTemporaryCulture(CultureInfo.GetCultureInfo(language)))
                Assert.Equal(new object[] { "Admin", language, 3 }, PlayerFeedback.InLanguage(new object[] { "Admin", title, 3 }));
        }
    }

    [Fact]
    public void PlainArgumentsStayAsTheyAre()
    {
        object[] args = { "Admin", "Surf", 2 };
        Assert.Same(args, PlayerFeedback.InLanguage(args));
    }

    // !timelimit true 600 fifteen minutes into a match wrote 10 into mp_timelimit, which counts from the match start, so the
    // match ended at the next round
    [Theory]
    [InlineData(900f, 600f, 25.0)]
    [InlineData(0f, 600f, 10.0)]
    [InlineData(-5f, 120f, 2.0)]
    public void CustomTimeLimitCountsFromTheMatchStart(float played, float seconds, double minutes)
    {
        Assert.Equal(minutes, TimeLimitManager.CustomTimeLimitMinutes(played, seconds), 3);
    }

    // GG1's extend vote adds minutes to mp_timelimit: 15 minutes played, 10 more set (mp_timelimit 25), 5 added
    [Fact]
    public void ExtendVoteLengthensTheCustomLimit() => Assert.Equal(900f, TimeLimitManager.ExtendedDuration(30 * 60f, 900f, 600f));

    [Fact]
    public void CustomLimitStaysWithoutAnExtend() => Assert.Equal(600f, TimeLimitManager.ExtendedDuration(25 * 60f, 900f, 600f));

    // Schedules go by the clock: the entry whose time came last is the one due, so a server that hibernated through 15:00
    // and 17:00 applies 17:00 when it wakes
    private static readonly List<ScheduleEntry> Schedule = new()
    {
        new ScheduleEntry { Time = "10:00", Mode = "Casual" },
        new ScheduleEntry { Time = "15:00", Mode = "Practice" },
        new ScheduleEntry { Time = "17:00", Mode = "Competitive" }
    };

    [Theory]
    [InlineData(21, 0, "Competitive", 17)]
    [InlineData(16, 59, "Practice", 15)]
    [InlineData(17, 0, "Competitive", 17)]
    [InlineData(12, 30, "Casual", 10)]
    public void LatestScheduleTimeIsDue(int hour, int minute, string mode, int dueHour)
    {
        DateTime now = new(2026, 12, 24, hour, minute, 0);
        var due = RotationManager.LatestDue(Schedule, now);
        Assert.NotNull(due);
        Assert.Equal(mode, due.Value.Entry.Mode);
        Assert.Equal(now.Date.AddHours(dueHour), due.Value.At);
    }

    // Before the day's first time, yesterday's last one is the latest
    [Fact]
    public void EarlyMorningIsYesterdaysLastEntry()
    {
        var due = RotationManager.LatestDue(Schedule, new DateTime(2026, 12, 24, 6, 0, 0));
        Assert.Equal("Competitive", due!.Value.Entry.Mode);
        Assert.Equal(new DateTime(2026, 12, 23, 17, 0, 0), due.Value.At);
    }

    // An entry comes due once: a later look at the clock finds the same time, which was already handled
    [Fact]
    public void AnEntryIsDueOnce()
    {
        var first = RotationManager.LatestDue(Schedule, new DateTime(2026, 12, 24, 17, 0, 30));
        var later = RotationManager.LatestDue(Schedule, new DateTime(2026, 12, 24, 17, 1, 0));
        Assert.Equal(first!.Value.At, later!.Value.At);
    }

    [Fact]
    public void NoTimesNoneDue() => Assert.Null(RotationManager.LatestDue(new[] { new ScheduleEntry { Time = "later" } }, DateTime.Now));
}
