using System.Globalization;
using CounterStrikeSharp.API.Core.Translations;
using GameModeManager.Common;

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
}
