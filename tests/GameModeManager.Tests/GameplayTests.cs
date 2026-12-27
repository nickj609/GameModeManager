using System.Globalization;
using CounterStrikeSharp.API.Core.Translations;
using GameModeManager.Common;
using GameModeManager.Rotation;
using GameModeManager.Settings;
using GameModeManager.Shared.Models;
using GameModeManager.Tests.Support;
using Microsoft.Extensions.Logging;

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

    // A setting with a permission header is for those admins: out of player votes unless it says "vote: true", like an action
    [Theory]
    [InlineData(null, null, true)]
    [InlineData("", null, true)]
    [InlineData("@css/root", null, false)]
    [InlineData("@css/root", true, true)]
    [InlineData(null, false, false)]
    [InlineData("@css/root", false, false)]
    public void PermissionKeepsASettingOutOfVotes(string? permission, bool? vote, bool inVotes) => Assert.Equal(inVotes, SettingsManager.InVotes(permission, vote));

    // A setting hidden from the menus ("// requires:" a plugin that isn't loaded) can't be changed by another plugin either.
    // It's refused before anything runs, so the menus need none of their services here.
    [Fact]
    public void HiddenSettingCantBeSetFromTheApi()
    {
        var menus = new SettingMenus(null!, null!, null!, null!, null!, null!, null!, null!);
        var setting = new Setting("bunny_hop", "enable_bunny_hop.cfg", "disable_bunny_hop.cfg") { Requires = "NoSuchPlugin" };
        Assert.True(SettingMenus.Hidden(setting));
        Assert.False(menus.ApplyFromApi(setting, true));

        var value = new ValueSetting("Round time") { Requires = "NoSuchPlugin" };
        value.Values.Add(new SettingValue("roundtime_05.cfg", "5 minutes"));
        Assert.False(menus.ApplyValueFromApi(value, "5 minutes"));
    }

    // "Now in effect" named next-round and restart changes from the last map on the new one. Map-change ones are for the
    // new map's first round, so they stay.
    [Fact]
    public void NewMapForgetsTheLastMapsPendingChanges()
    {
        var menus = new SettingMenus(null!, null!, null!, null!, null!, null!, null!, null!);
        Hidden.Call(menus, "Pending", SettingApplies.NextRound, "Round time");
        Hidden.Call(menus, "Pending", SettingApplies.Restart, "Max rounds");
        Hidden.Call(menus, "Pending", SettingApplies.MapChange, "Bots");

        menus.OnMapStart("de_dust2");

        var pending = Hidden.Field<Dictionary<SettingApplies, List<string>>>(menus, "_pending");
        Assert.Equal(new[] { SettingApplies.MapChange }, pending.Keys);
        Assert.Equal(new[] { "Bots" }, pending[SettingApplies.MapChange]);
    }

    // CustomTimeLimit 0 made the empty server's rotation timer fire every frame, and ReadyPercent wasn't checked at all
    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public void CustomTimeLimitMustBeAboveZero(int seconds)
    {
        var config = new Config();
        config.Rotation.CustomTimeLimit = seconds;
        var logger = new WarningCounter();
        config.Validate(logger);
        Assert.Equal(600, config.Rotation.CustomTimeLimit);
        Assert.Equal(1, logger.Warnings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(101)]
    public void ReadyPercentIsFromOneToAHundred(int percent)
    {
        var config = new Config();
        config.Warmup.ReadyPercent = percent;
        var logger = new WarningCounter();
        config.Validate(logger);
        Assert.Equal(100, config.Warmup.ReadyPercent);
        Assert.Equal(1, logger.Warnings);
    }

    [Fact]
    public void GoodValuesStay()
    {
        var config = new Config();
        config.Rotation.CustomTimeLimit = 300;
        config.Warmup.ReadyPercent = 60;
        var logger = new WarningCounter();
        config.Validate(logger);
        Assert.Equal(300, config.Rotation.CustomTimeLimit);
        Assert.Equal(60, config.Warmup.ReadyPercent);
        Assert.Equal(0, logger.Warnings);
    }

    private sealed class WarningCounter : ILogger
    {
        public int Warnings { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
                Warnings++;
        }
    }
}
