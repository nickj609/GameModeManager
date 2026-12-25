using GameModeManager.Integrations.SimpleAdmin;
using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Panel;

// The Moderation page's writes: the fields are checked again on the server (PanelData.Check), then go into CS2-SimpleAdmin's
// console commands. Nothing a panel user types may end the quotes it's put in or start another command.
public class ModerationCommandTests
{
    private const string SteamId = "76561198000000000";

    private static string? Check(string field, string value) =>
        Hidden.Call<string?>(typeof(PanelData), "Check", new PanelCommand { Args = new() { [field] = value } }, new PanelDataAction { Fields = new() { field } });

    private static string? Line(string list, string action, Dictionary<string, string> args) =>
        new SimpleAdminData().Command(list, action, new PanelCommand { Args = args });

    [Theory]
    [InlineData("steamid", SteamId)]
    [InlineData("minutes", "0")]
    [InlineData("minutes", "60")]
    [InlineData("minutes", "5256000")]           // Ten years
    [InlineData("reason", "")]
    [InlineData("reason", "Cheating (aimbot), see the demo")]
    [InlineData("group", "moderators")]
    [InlineData("amount", "500")]
    [InlineData("amount", "-999999")]
    [InlineData("name", "Server owner")]
    [InlineData("flags", "@css/ban,@css/kick")]
    [InlineData("flags", "#moderators")]
    [InlineData("immunity", "0")]
    [InlineData("immunity", "100000")]
    public void AcceptsValidFields(string field, string value) => Assert.Null(Check(field, value));

    [Theory]
    [InlineData("steamid", "76561198000000000 ; quit")]
    [InlineData("steamid", "#1")]
    [InlineData("minutes", "")]
    [InlineData("minutes", "-1")]
    [InlineData("minutes", "5256001")]
    [InlineData("minutes", "1.5")]
    [InlineData("minutes", "60; quit")]
    [InlineData("minutes", "60 \"x\"")]
    [InlineData("reason", "x\" ; quit ; \"")]
    [InlineData("reason", "x; quit")]
    [InlineData("reason", "x\\")]
    [InlineData("reason", "two\nlines")]
    [InlineData("group", "")]
    [InlineData("group", "mods\"")]
    [InlineData("group", "mods;quit")]
    [InlineData("amount", "0")]
    [InlineData("amount", "1000000")]
    [InlineData("amount", "-1000000")]
    [InlineData("amount", "ten")]
    [InlineData("name", "")]
    [InlineData("name", "Nick\" \"@css/root")]
    [InlineData("flags", "@css/ban\" ; quit ; \"")]
    [InlineData("flags", "")]
    [InlineData("immunity", "-1")]
    [InlineData("immunity", "100001")]
    [InlineData("immunity", "99 ; quit")]
    public void RefusesBadFields(string field, string value) => Assert.NotNull(Check(field, value));

    [Fact]
    public void RefusesFieldsItDoesntKnow() => Assert.Equal("That field isn't known.", Check("command", "quit"));

    [Fact]
    public void ChecksTheLengthOfTextFields()
    {
        Assert.Null(Check("reason", new string('r', 128)));
        Assert.NotNull(Check("reason", new string('r', 129)));
        Assert.Null(Check("group", new string('g', 32)));
        Assert.NotNull(Check("group", new string('g', 33)));
        Assert.Null(Check("name", new string('n', 64)));
        Assert.NotNull(Check("name", new string('n', 65)));
    }

    // int.TryParse takes white space around a number, line breaks too, and SimpleAdminData.Command puts the field in the
    // console line as it came. CounterStrikeSharp hands the line to the engine as it is, and the engine runs each line, so
    // "5\n" with the reason "quit" makes "css_addban <id> 5" and then "quit". The panel's Moderate page trims what it sends,
    // but this check is meant to hold on its own.
    [Theory]
    [InlineData("minutes", "5\n")]
    [InlineData("minutes", "\n5")]
    [InlineData("minutes", " 5 ")]
    [InlineData("immunity", "10\r\n")]
    [InlineData("amount", "5\t")]
    public void RefusesNumbersWithWhiteSpace(string field, string value) => Assert.NotNull(Check(field, value));

    [Theory]
    [InlineData("bans", "ban", "60", "Cheating", "css_addban 76561198000000000 60 \"Cheating\"")]
    [InlineData("bans", "ban", "0", "", "css_addban 76561198000000000 0")]
    [InlineData("bans", "ban", "0", "   ", "css_addban 76561198000000000 0")]
    [InlineData("mutes", "mute", "30", "Mic spam", "css_addmute 76561198000000000 30 \"Mic spam\"")]
    [InlineData("mutes", "gag", "30", "Spam", "css_addgag 76561198000000000 30 \"Spam\"")]
    [InlineData("mutes", "silence", "1440", "Both", "css_addsilence 76561198000000000 1440 \"Both\"")]
    public void TimedActionsUseSimpleAdminsCommands(string list, string action, string minutes, string reason, string expected) =>
        Assert.Equal(expected, Line(list, action, new() { ["steamid"] = SteamId, ["minutes"] = minutes, ["reason"] = reason }));

    [Theory]
    [InlineData("bans", "unban", "css_unban 76561198000000000")]
    [InlineData("mutes", "unmute", "css_unmute 76561198000000000")]
    [InlineData("mutes", "ungag", "css_ungag 76561198000000000")]
    [InlineData("mutes", "unsilence", "css_unsilence 76561198000000000")]
    [InlineData("admins", "removeadmin", "css_deladmin 76561198000000000")]
    public void RowActionsNameThePlayer(string list, string action, string expected) =>
        Assert.Equal(expected, Line(list, action, new() { ["steamid"] = SteamId }));

    [Fact]
    public void AddsAdminsAndGroups()
    {
        Assert.Equal("css_addadmin 76561198000000000 \"Server owner\" \"@css/root\" 100 0",
            Line("admins", "addadmin", new() { ["steamid"] = SteamId, ["name"] = " Server owner ", ["flags"] = "@css/root", ["immunity"] = "100", ["minutes"] = "0" }));
        // SimpleAdmin's groups start with #, whether or not it was typed
        Assert.Equal("css_addgroup \"#mods\" \"@css/kick,@css/ban\" 50",
            Line("groups", "addgroup", new() { ["group"] = "mods", ["flags"] = "@css/kick @css/ban", ["immunity"] = "50" }));
        Assert.Equal("css_addgroup \"#mods\" \"@css/kick\" 50",
            Line("groups", "addgroup", new() { ["group"] = "#mods", ["flags"] = "@css/kick", ["immunity"] = "50" }));
        Assert.Equal("css_delgroup \"#mods\"", Line("groups", "removegroup", new() { ["group"] = "mods" }));
    }

    // SimpleAdmin splits flags on commas only: with spaces, all of them were saved as one flag that gives nothing
    [Theory]
    [InlineData("@css/ban @css/kick", "@css/ban,@css/kick")]
    [InlineData(" @css/ban,@css/kick, @css/ban ", "@css/ban,@css/kick")]
    [InlineData("#mod", "#mod")]
    public void FlagsAreSentAsSimpleAdminReadsThem(string typed, string sent)
    {
        Assert.Equal(sent, SimpleAdminData.FlagList(typed));
        Assert.Equal($"css_addadmin {SteamId} \"Mod\" \"{sent}\" 50 0",
            Line("admins", "addadmin", new() { ["steamid"] = SteamId, ["name"] = "Mod", ["flags"] = typed, ["immunity"] = "50", ["minutes"] = "0" }));
    }

    // css_warn <#userid> [minutes] [reason]: without the time, the reason was read as the time and saved as "Unknown"
    [Fact]
    public void AWarningSendsItsTimeBeforeTheReason()
    {
        Assert.Equal("css_warn #5 0 \"1d ban evasion\"", SimpleAdminData.WarnLine(5, "1d ban evasion"));
        Assert.Equal("css_warn #5 0", SimpleAdminData.WarnLine(5, ""));
    }

    [Theory]
    [InlineData("bans", "delete")]
    [InlineData("admins", "ban")]
    [InlineData("nope", "ban")]
    public void OffersOnlyItsOwnActions(string list, string action) =>
        Assert.Null(Line(list, action, new() { ["steamid"] = SteamId, ["minutes"] = "0", ["reason"] = "" }));

    // Every action SimpleAdmin offers (Warn aside: it looks for the player on the server), with hostile values in each field.
    // Each one is refused by the check, or makes a single console line whose quotes still pair up.
    [Fact]
    public void HostileValuesNeverBreakOutOfTheLine()
    {
        string[] hostile =
        {
            "x\" ; quit ; \"", "x\"; quit", "x;quit", "x\\\"", "x\nquit", "x\rquit", "x\0", "\"", ";", "x // quit",
            "76561198000000000;quit", "60;quit", "60 \"quit\"", "@css/root\" \"quit", "#mods\";quit"
        };
        var valid = new Dictionary<string, string>
        {
            ["steamid"] = SteamId, ["minutes"] = "60", ["reason"] = "Spam", ["group"] = "mods", ["name"] = "Nick", ["flags"] = "@css/kick", ["immunity"] = "10"
        };
        int checkedLines = 0;
        foreach (PanelDataList list in new SimpleAdminData().Lists)
        {
            foreach (PanelDataAction action in list.Actions.Where(a => a.Id != "warn"))
            {
                foreach (string field in action.Fields)
                {
                    foreach (string value in hostile)
                    {
                        var args = action.Fields.ToDictionary(f => f, f => valid[f]);
                        args[field] = value;
                        var command = new PanelCommand { Args = args };
                        if (Hidden.Call<string?>(typeof(PanelData), "Check", command, action) != null)
                            continue;

                        string? line = new SimpleAdminData().Command(list.Id, action.Id, command);
                        Assert.NotNull(line);
                        Assert.True(IsOneSafeLine(line!), $"{list.Id}/{action.Id} with {field} = {value} made: {line}");
                        checkedLines++;
                    }
                }
            }
        }
        // Some hostile values are harmless where they land (a quote-free reason): those lines were checked too
        Assert.True(checkedLines > 0);
    }

    // One command: no line breaks or other control characters, no ; outside quotes, and every quote closed
    private static bool IsOneSafeLine(string line)
    {
        bool quoted = false;
        foreach (char c in line)
        {
            if (char.IsControl(c) || c == '\\')
                return false;
            if (c == '"')
                quoted = !quoted;
            else if (c == ';' && !quoted)
                return false;
        }
        return !quoted && line.StartsWith("css_", StringComparison.Ordinal);
    }
}
