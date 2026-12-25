using GameModeManager.Panel;

namespace GameModeManager.Tests.Panel;

// The web console's line check: one command at a time, and never one that shows or changes the server's passwords
public class PanelConsoleTests
{
    private const string Passwords = "The panel doesn't send commands that show or change the server's passwords.";

    [Theory]
    [InlineData("status")]
    [InlineData("css_plugins list")]
    [InlineData("mp_restartgame 1")]
    [InlineData("changelevel de_dust2; mp_warmup_end")]
    [InlineData("say \"Server restarts in 5 minutes\"")]
    [InlineData("sv_cheats 0")]
    [InlineData("rcon_address")]                  // Only these words, not every ConVar starting with rcon
    [InlineData("  status  ")]
    public void AllowsOrdinaryCommands(string line) => Assert.Null(PanelConsole.Refuse(line));

    [Theory]
    [InlineData("rcon_password")]
    [InlineData("rcon_password newpassword")]
    [InlineData("RCON_PASSWORD")]
    [InlineData("sv_password")]
    [InlineData("sv_password secret")]
    [InlineData("SV_Password \"secret\"")]
    [InlineData("rcon status")]
    [InlineData("status;sv_password secret")]      // After a semicolon...
    [InlineData("status ; rcon_password x")]
    [InlineData("echo \"x\";\"sv_password\" y")]   // ...or in quotes
    [InlineData("say hi\tsv_password")]
    [InlineData("tv_password")]
    [InlineData("tv_password secret")]
    [InlineData("status; TV_RelayPassword x")]
    [InlineData("find rcon_password")]
    [InlineData("alias x rcon_password;x")]
    [InlineData("echo my_rcon_password_is")]       // rcon_password anywhere at all
    public void RefusesPasswordCommandsAnywhereInTheLine(string line) => Assert.Equal(Passwords, PanelConsole.Refuse(line));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void AsksForACommand(string line) => Assert.Equal("Type a command.", PanelConsole.Refuse(line));

    [Theory]
    [InlineData("status\nquit")]
    [InlineData("status\rquit")]
    [InlineData("status\r\nsv_password x")]
    public void RefusesMoreThanOneLine(string line) => Assert.Equal("One command, up to 512 characters.", PanelConsole.Refuse(line));

    // RCON ends a line at a NUL, so the log would show more than ran; the other control characters go with it
    [Theory]
    [InlineData("status\0quit")]
    [InlineData("say \u001b[31mhello")]
    [InlineData("echo \u007f")]
    [InlineData("echo a\u0085b")]
    [InlineData("status\0")]
    public void RefusesControlCharacters(string line) => Assert.Equal("A command can't have control characters.", PanelConsole.Refuse(line));

    [Fact]
    public void AllowsATabBetweenWords() => Assert.Null(PanelConsole.Refuse("say\thello"));

    [Fact]
    public void AllowsUpTo512Characters()
    {
        Assert.Null(PanelConsole.Refuse("echo " + new string('x', 507)));
        Assert.Equal("One command, up to 512 characters.", PanelConsole.Refuse("echo " + new string('x', 508)));
    }

    [Fact]
    public void SaysWhenTheConsoleIsOff()
    {
        var (target, problem) = PanelConsole.Where(false);
        Assert.Null(target);
        Assert.Contains("Panel.Console", problem);
    }

    // A setting prints nothing, so the console doesn't wait 3 seconds for it. Anything that may answer keeps the full wait
    [Theory]
    [InlineData("mp_roundtime 5", true)]
    [InlineData("SV_CHEATS 0", true)]
    [InlineData("mp_roundtime", false)]
    [InlineData("status", false)]
    [InlineData("mp_roundtime 5; status", false)]
    [InlineData("css_plugins list", false)]
    public void KnowsASettingFromACommand(string line, bool setting) => Assert.Equal(setting, PanelConsole.IsSetting(line));
}
