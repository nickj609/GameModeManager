using GameModeManager.Integrations.VIPCore;
using GameModeManager.Panel;
using GameModeManager.Tests.Support;

namespace GameModeManager.Tests.Integrations;

// VIPCore's VIPs page: its groups and time unit come from its own config files, its writes are its console commands
public sealed class VipCoreTests : IDisposable
{
    private const string SteamId = "76561198000000000";
    private readonly CssFolder _css = new();

    public void Dispose() => _css.Dispose();

    private VipCoreData Connected(int timeMode, string groups = "{ \"VIP\": {}, \"Gold VIP\": {} }")
    {
        _css.Write("configs/plugins/VIPCore/vip_core.json",
            $$"""{ "TimeMode": {{timeMode}}, "ServerId": 7, "Connection": { "Host": "db", "Database": "vip", "User": "u", "Password": "p" } }""");
        _css.Write("configs/plugins/VIPCore/vip.json", groups);
        var vipCore = new VipCoreData();
        var (database, problem) = vipCore.Connect();
        Assert.Null(problem);
        Assert.NotNull(database);
        return vipCore;
    }

    private static PanelCommand Args(string group = "VIP", string minutes = "90") =>
        new() { Args = new() { ["steamid"] = SteamId, ["group"] = group, ["minutes"] = minutes } };

    // TimeMode: 0 seconds, 1 minutes, 2 hours, 3 days. Rounded up, as 0 would be permanent
    [Theory]
    [InlineData(0, "90", "5400")]
    [InlineData(1, "90", "90")]
    [InlineData(2, "90", "2")]
    [InlineData(2, "60", "1")]
    [InlineData(2, "1", "1")]
    [InlineData(3, "1", "1")]
    [InlineData(3, "1440", "1")]
    [InlineData(3, "1441", "2")]
    [InlineData(1, "0", "0")]
    public void LengthsAreInVipCoresUnit(int timeMode, string minutes, string sent)
    {
        VipCoreData vipCore = Connected(timeMode);
        Assert.Equal($"css_vip_adduser {SteamId} \"VIP\" {sent}", vipCore.Command("vips", "addvip", Args(minutes: minutes)));
        Assert.Equal($"css_vip_updateuser {SteamId} -s {sent}", vipCore.Command("vips", "settime", Args(minutes: minutes)));
    }

    [Fact]
    public void ChangesGroupsAndRemovesVips()
    {
        VipCoreData vipCore = Connected(0);
        Assert.Equal($"css_vip_updateuser {SteamId} \"Gold VIP\" -s", vipCore.Command("vips", "setgroup", Args("Gold VIP")));
        Assert.Equal($"css_vip_deleteuser {SteamId}", vipCore.Command("vips", "removevip", Args()));
        Assert.Null(vipCore.Command("vips", "ban", Args()));
    }

    // A group name goes into the console line in quotes: names that could break out of them aren't offered, nor VIPCore's
    // own "-" and "-s" switches
    [Fact]
    public void OffersOnlyGroupsThatAreSafeInAConsoleLine()
    {
        VipCoreData vipCore = Connected(0, """{ "VIP": {}, "Bad\"Group": {}, "Gold;quit": {}, "Back\\slash": {}, "-": {}, "-s": {}, "": {}, "Line\nBreak": {} }""");
        Assert.Equal(new[] { "VIP" }, vipCore.Lists.Single().Groups);
        Assert.Null(vipCore.Refusal("vips", "addvip", Args("VIP")));
        Assert.Equal("VIPCore has no group with that name.", vipCore.Refusal("vips", "addvip", Args("Bad\"Group")));
        Assert.Equal("VIPCore has no group with that name.", vipCore.Refusal("vips", "setgroup", Args("vip")));   // Names are exact
        Assert.Null(vipCore.Refusal("vips", "removevip", Args("anything")));
    }

    [Fact]
    public void SearchesOnlyThroughParameters()
    {
        VipCoreData vipCore = Connected(0);
        const string search = "x' OR 1=1 -- %_\\";
        DataQuery query = vipCore.Query("vips", "", search)!;
        Assert.DoesNotContain(search, query.Select);
        Assert.DoesNotContain(search, query.Count);
        Assert.Equal(7L, query.Parameters["@sid"]);
        Assert.Equal("%x' OR 1=1 -- \\%\\_\\\\%", query.Parameters["@like"]);
        Assert.Equal(-1L, query.Parameters["@account"]);   // Not a SteamID64: matches no account

        // A SteamID64 is VIPCore's account id: the SteamID64 less 76561197960265728
        Assert.Equal(39734272L, vipCore.Query("vips", "", SteamId)!.Parameters["@account"]);
        Assert.Null(vipCore.Query("bans", "", ""));
    }

    [Fact]
    public void RefusesSqlite()
    {
        _css.Write("configs/plugins/VIPCore/vip_core.json", """{ "Connection": { "Type": "sqlite", "Host": "x", "Database": "vip", "User": "u" } }""");
        _css.Write("configs/plugins/VIPCore/vip.json", "{}");
        var (database, problem) = new VipCoreData().Connect();
        Assert.Null(database);
        Assert.Contains("MySQL and MariaDB only", problem);
    }
}
