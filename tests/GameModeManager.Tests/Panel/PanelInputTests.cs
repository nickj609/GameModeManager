using GameModeManager.Panel;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameModeManager.Tests.Panel;

// The checks on what the web panel sends. The values end up in console lines (in quotes) and SQL parameters, so anything
// that could close a quote, start a second command or break a line must be refused, and ordinary text must pass.
public class PanelInputTests
{
    [Theory]
    [InlineData("76561197960265728")]
    [InlineData("76561198000000000")]
    [InlineData("76561199999999999")]
    public void IsSteamIdAcceptsSteamId64s(string value) => Assert.True(PanelData.IsSteamId(value));

    [Theory]
    [InlineData("")]
    [InlineData("7656119800000000")]                          // 16 digits
    [InlineData("765611980000000000")]                        // 18 digits
    [InlineData("12345678901234567")]                         // not a SteamID64
    [InlineData("7656119800000000a")]
    [InlineData(" 7656119800000000")]
    [InlineData("7656119800000000 ")]
    [InlineData("7656119800000000;")]
    [InlineData("7656119800000000\"")]
    [InlineData("765611980000000\n0")]
    [InlineData("7656119\u0660\u0660\u0660\u0660\u0660\u0660\u0660\u0660\u0660\u0660")]   // Arabic-Indic digits: char.IsDigit, not ASCII
    [InlineData("STEAM_0:1:1234567")]
    public void IsSteamIdRefusesEverythingElse(string value) => Assert.False(PanelData.IsSteamId(value));

    [Theory]
    [InlineData("@css/ban")]
    [InlineData("@css/ban,@css/kick")]
    [InlineData("@css/ban @css/kick")]
    [InlineData("#moderator")]
    [InlineData("@my_plugin/some-flag")]
    public void IsFlagsAcceptsFlagsAndGroups(string value) => Assert.True(PanelData.IsFlags(value));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("@css/ban\" \"@css/root")]   // would close the quotes the flags go in
    [InlineData("@css/ban;quit")]
    [InlineData("@css/ban\nquit")]
    [InlineData("@css/ban\\")]
    [InlineData("@css/ban'")]
    [InlineData("@css/b\u00e1n")]            // a letter that isn't ASCII
    public void IsFlagsRefusesOtherCharacters(string value) => Assert.False(PanelData.IsFlags(value));

    [Fact]
    public void IsFlagsAllowsUpTo256Characters()
    {
        Assert.True(PanelData.IsFlags(new string('a', 256)));
        Assert.False(PanelData.IsFlags(new string('a', 257)));
    }

    [Theory]
    [InlineData("Cheating")]
    [InlineData("Toxic in chat (warned twice)")]
    [InlineData("It's a ban: 'aimbot' & wallhack, 100%!")]
    [InlineData("see https://example.com/rules")]
    [InlineData("\u00dcbel, \u4e2d\u6587, \u0440\u0443\u0441\u0441\u043a\u0438\u0439")]
    public void CleanTextAcceptsOrdinaryText(string value) => Assert.True(PanelData.CleanText(value, 128, false));

    [Theory]
    [InlineData("say \"hi\"")]            // a quote ends the quoted argument...
    [InlineData("x\"; quit; \"")]         // ...and could start another command
    [InlineData("ban; quit")]
    [InlineData("a\\\" b")]               // a backslash escapes a quote for some parsers
    [InlineData("line\nquit")]
    [InlineData("line\rquit")]
    [InlineData("tab\there")]
    [InlineData("nul\0")]
    [InlineData("\u001b[31mred")]
    [InlineData("del\u007f")]
    [InlineData("next line\u0085")]       // NEL, a C1 control character
    [InlineData("chat \u0007colour")]     // CS2's chat colours are control characters too
    public void CleanTextRefusesQuotesSemicolonsBackslashesAndControlCharacters(string value) =>
        Assert.False(PanelData.CleanText(value, 128, true));

    [Fact]
    public void CleanTextKeepsToTheLimit()
    {
        Assert.True(PanelData.CleanText(new string('x', 64), 64, false));
        Assert.False(PanelData.CleanText(new string('x', 65), 64, false));
    }

    [Theory]
    [InlineData("", true, true)]
    [InlineData("", false, false)]
    [InlineData("   ", true, true)]
    [InlineData("   ", false, false)]
    public void CleanTextAllowsEmptyOnlyWhenAsked(string value, bool allowEmpty, bool expected) =>
        Assert.Equal(expected, PanelData.CleanText(value, 32, allowEmpty));

    [Theory]
    [InlineData(2, "T")]
    [InlineData(3, "CT")]
    [InlineData(1, "Spectator")]
    [InlineData(0, "")]
    [InlineData(4, "")]
    public void TeamNames(byte team, string name) => Assert.Equal(name, PanelServerData.TeamName(team));

    // Kick and Message check what they're sent before they look for the player on the server
    [Theory]
    [InlineData("admins", "kick", "76561198000000000", "offered")]
    [InlineData("players", "ban", "76561198000000000", "offered")]
    [InlineData("players", "kick", "", "SteamID64")]
    [InlineData("players", "kick", "76561198000000000\" ; quit", "SteamID64")]
    [InlineData("players", "message", "#1", "SteamID64")]
    public void ModerateRefusesBeforeLookingForThePlayer(string list, string action, string steamId, string reason)
    {
        var command = new PanelCommand { Name = "moderate", Args = new() { ["list"] = list, ["action"] = action, ["steamid"] = steamId, ["text"] = "hi" } };
        PanelResult result = PanelServerData.Moderate(command, NullLogger.Instance);
        Assert.False(result.Ok);
        Assert.Contains(reason, result.Message);
    }
}
