using GameModeManager.Panel;

namespace GameModeManager.Tests.Panel;

// Which panel commands wait for the next map: while the map changes, those that change the game are refused
public class PanelCommandTests
{
    [Theory]
    [InlineData("query")]
    [InlineData("skins")]
    [InlineData("store")]
    [InlineData("whois")]
    public void ReadingDoesNotChangeTheGame(string name) => Assert.False(new PanelCommand { Name = name }.ChangesTheGame());

    [Theory]
    [InlineData("console")]
    [InlineData("change_map")]
    [InlineData("set_setting")]
    [InlineData("moderate")]
    [InlineData("end_round")]
    [InlineData("skin_set")]
    [InlineData("store_do")]
    [InlineData("plugin")]
    [InlineData("")]                 // An unknown or empty name too: it would be refused by name later anyway
    public void EverythingElseChangesTheGame(string name) => Assert.True(new PanelCommand { Name = name }.ChangesTheGame());
}
