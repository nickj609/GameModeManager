using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Panel;

// The Admin page's free text: the hostname and team names go in quotes on a console line, and a follow-up's setting names
// into chat. Only the refusals are run here, as an accepted value goes on to the server's console.
public class PanelCommandsTests
{
    private static PanelResult SetServerText(string value, int max, bool allowEmpty) =>
        Hidden.Call<PanelResult>(typeof(PanelCommands), "SetServerText", "hostname", value, max, allowEmpty, "The hostname");

    [Theory]
    [InlineData("My server\"; rcon_password x; \"")]
    [InlineData("My server; quit")]
    [InlineData("My server\\")]
    [InlineData("My server\nquit")]
    [InlineData("My\u0007server")]
    [InlineData("")]
    [InlineData("   ")]
    public void RefusesHostnamesThatCouldBreakTheLine(string value)
    {
        PanelResult result = SetServerText(value, 64, false);
        Assert.False(result.Ok);
        Assert.Equal("The hostname can be up to 64 characters, without quotes, semicolons, backslashes or line breaks, and can't be empty.", result.Message);
    }

    [Fact]
    public void RefusesTextOverItsLength()
    {
        PanelResult result = SetServerText(new string('x', 33), 32, true);
        Assert.False(result.Ok);
        // A team name may be empty (back to the default), so the message doesn't ask for one
        Assert.Equal("The hostname can be up to 32 characters, without quotes, semicolons, backslashes or line breaks.", result.Message);
    }

    [Theory]
    [InlineData("Bunny hop, Infinite ammo", "Bunny hop, Infinite ammo")]
    [InlineData("  Bunny hop\n, \u0004Infinite\u0001 ammo\r ", "Bunny hop, Infinite ammo")]
    [InlineData("", "")]
    public void KeepsSettingNamesPlain(string sent, string said) =>
        Assert.Equal(said, Hidden.Call<string>(typeof(PanelCommands), "SettingNames", new PanelCommand { Args = new() { ["settings"] = sent } }));

    [Fact]
    public void CutsSettingNamesAt128Characters() =>
        Assert.Equal(new string('s', 128), Hidden.Call<string>(typeof(PanelCommands), "SettingNames", new PanelCommand { Args = new() { ["settings"] = new string('s', 300) } }));
}
