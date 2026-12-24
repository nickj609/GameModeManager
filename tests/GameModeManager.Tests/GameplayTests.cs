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
}
