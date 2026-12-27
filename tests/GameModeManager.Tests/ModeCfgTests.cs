using GameModeManager.Modes;
using Microsoft.Extensions.Logging;

namespace GameModeManager.Tests;

// What a mode's cfgs leave behind, read without a server: the rules the web panel lists and the plugins !game takes commands from
public sealed class ModeCfgTests
{
    private static ModeCfg? Read(string config, Dictionary<string, string> files) => ModeCfg.Read(config, path => files.GetValueOrDefault(path));

    private static string? Rule(string name, string config, Dictionary<string, string> files) => Read(config, files)!.Rules.GetValueOrDefault(name);

    // Each cfg runs over the one before it: the mode's, which runs before the map loads, then the map load's server.cfg and the
    // game's own for the game type, then the mode's settings
    [Fact]
    public void TheLastCfgWins()
    {
        var files = new Dictionary<string, string>
        {
            ["comp.cfg"] = "game_type 0\ngame_mode 1\nmp_maxrounds 1; mp_buytime 1; mp_startmoney 1; sv_gravity 400; mp_free_armor 1",
            ["server.cfg"] = "mp_maxrounds 2; mp_buytime 2; mp_startmoney 2; sv_gravity 800",
            ["gamemode_competitive.cfg"] = "mp_maxrounds 3; mp_buytime 3; mp_startmoney 3",
            ["gamemode_competitive_server.cfg"] = "mp_buytime 4",
        };
        Dictionary<string, string> rules = Read("comp.cfg", files)!.Rules;
        Assert.Equal(new Dictionary<string, string> { ["mp_maxrounds"] = "3", ["mp_buytime"] = "4", ["mp_startmoney"] = "3", ["mp_free_armor"] = "1", ["sv_gravity"] = "800" }, rules);

        files["comp_settings.cfg"] = "mp_startmoney 16000";
        Assert.Equal("16000", Rule("mp_startmoney", "comp", files));   // And a mode's Config can leave out .cfg
    }

    // What the mode's cfg leaves for the map start or later comes after the map load's cfgs
    [Theory]
    [InlineData("exec_after_map_start")]
    [InlineData("exec_after_delay 5")]
    public void WhatTheModeLeavesForLaterComesAfterTheMapLoad(string later)
    {
        var files = new Dictionary<string, string> { ["comp.cfg"] = $"game_type 0; game_mode 1\n{later} \"mp_maxrounds 9\"", ["server.cfg"] = "mp_maxrounds 2" };
        Assert.Equal("9", Rule("mp_maxrounds", "comp.cfg", files));
    }

    // Only one command runs at each round's start, and RoundStartHook gives the mode's own back after server.cfg's
    [Fact]
    public void TheModesOwnRoundStartStays()
    {
        var files = new Dictionary<string, string> { ["a.cfg"] = "exec_after_round_start \"mp_maxrounds 9\"", ["server.cfg"] = "exec_after_round_start \"mp_maxrounds 5\"" };
        Assert.Equal("9", Rule("mp_maxrounds", "a.cfg", files));
        files["a.cfg"] = "mp_maxrounds 1";
        Assert.Equal("5", Rule("mp_maxrounds", "a.cfg", files));
    }

    // Kus's modes run gamemode_casual.cfg at the start of their settings cfg, then the same settings cfgs again after it
    [Fact]
    public void ACfgRunsAgain()
    {
        var files = new Dictionary<string, string>
        {
            ["awp.cfg"] = "exec no_buying.cfg\nexec awp_settings.cfg",
            ["awp_settings.cfg"] = "exec gamemode_casual.cfg\nexec no_buying",
            ["no_buying.cfg"] = "mp_buytime 0",
        };
        Assert.Equal("0", Rule("mp_buytime", "awp.cfg", files));
    }

    // Run at a map start, after a delay or at each round's start, they come after what the cfg sets itself
    [Theory]
    [InlineData("exec_after_map_start \"exec late.cfg\"")]
    [InlineData("exec_after_map_start exec late.cfg")]
    [InlineData("exec_after_delay 5 \"exec late.cfg\"")]
    [InlineData("exec_after_delay 5 exec late.cfg")]
    [InlineData("exec_after_round_start \"exec late.cfg\"")]
    [InlineData("exec_after_delay 1 \"mp_friendlyfire 0; mp_maxrounds 9\"")]
    public void WhatRunsLaterCounts(string line)
    {
        var files = new Dictionary<string, string> { ["a.cfg"] = $"{line}\nmp_maxrounds 5", ["late.cfg"] = "mp_maxrounds 9" };
        Assert.Equal("9", Rule("mp_maxrounds", "a.cfg", files));
    }

    // alltalk_on.cfg runs itself at each round's start, and a cfg can exec itself: neither may go round for ever
    [Fact]
    public void ACfgInsideItselfEnds()
    {
        var files = new Dictionary<string, string>
        {
            ["a.cfg"] = "exec a.cfg\nexec b.cfg\nexec_after_delay 1 \"exec c.cfg\"",
            ["b.cfg"] = "exec a.cfg\nsv_full_alltalk 1\nexec_after_round_start \"exec b.cfg\"",
            ["c.cfg"] = "exec_after_delay 1 \"exec c.cfg\"\nmp_maxrounds 3",
        };
        Dictionary<string, string> rules = Read("a.cfg", files)!.Rules;
        Assert.Equal("1", rules["sv_full_alltalk"]);
        Assert.Equal("3", rules["mp_maxrounds"]);
    }

    // No weapon is a value, a name alone only shows one, and nothing but the rules comes along
    [Fact]
    public void OnlyRulesWithAValueAreKept()
    {
        var files = new Dictionary<string, string> { ["a.cfg"] = "MP_T_Default_Secondary \"\" // none\nmp_maxrounds\nrcon_password hunter2\nsv_cheats 1\nsv_full_alltalk \"true\"\nmp_friendlyfire false" };
        Assert.Equal(new Dictionary<string, string> { ["mp_friendlyfire"] = "0", ["mp_t_default_secondary"] = "", ["sv_full_alltalk"] = "1" }, Read("a.cfg", files)!.Rules);
    }

    // A server has the game's own cfgs only inside its VPK
    [Fact]
    public void TheGamesOwnCfgsAreKnownWithoutTheirFiles()
    {
        var files = new Dictionary<string, string> { ["a.cfg"] = "game_type 0; game_mode 6", ["b.cfg"] = "game_type 1; game_mode 0", ["b_settings.cfg"] = "exec gamemode_retakecasual.cfg" };
        Assert.Equal("0.67", Rule("mp_roundtime", "a.cfg", files));
        Assert.Equal("weapon_glock", Rule("mp_t_default_secondary", "b.cfg", files));
        Assert.Equal("1", Rule("mp_buy_anywhere", "b.cfg", files));

        files["gamemode_rush.cfg"] = "mp_roundtime 5";   // The server's own copy counts instead
        Assert.Equal("5", Rule("mp_roundtime", "a.cfg", files));
    }

    // MatchZy's cfg for the match it starts, or its practice, runs over the mode's
    [Theory]
    [InlineData("1", 1, "24")]
    [InlineData("1", 2, "16")]
    [InlineData("2", 1, "99")]
    [InlineData("0", 1, "7")]
    [InlineData(null, 1, "24")]
    public void MatchZysCfgComesLast(string? start, int gameMode, string rounds)
    {
        var files = new Dictionary<string, string>
        {
            ["comp.cfg"] = $"game_type 0; game_mode {gameMode}\ncss_plugins load \"plugins/disabled/MatchZy/MatchZy.dll\"" + (start != null ? $"\nmatchzy_autostart_mode {start}" : ""),
            ["comp_settings.cfg"] = "mp_maxrounds 7",
            ["MatchZy/live.cfg"] = "mp_maxrounds 30\nexec MatchZy/live_override.cfg",
            ["MatchZy/live_override.cfg"] = "mp_maxrounds 24",
            ["MatchZy/live_wingman.cfg"] = "mp_maxrounds 16",
            ["MatchZy/prac.cfg"] = "mp_maxrounds 99",
        };
        Assert.Equal(rounds, Rule("mp_maxrounds", "comp.cfg", files));

        // The mode doesn't say, and MatchZy's config does
        files["MatchZy/config.cfg"] = "matchzy_autostart_mode 0";
        Assert.Equal(start == null ? "7" : rounds, Rule("mp_maxrounds", "comp.cfg", files));

        // Without the plugin, MatchZy's cfgs run for nobody
        files["comp.cfg"] = files["comp.cfg"].Replace("css_plugins load", "echo");
        Assert.Equal("7", Rule("mp_maxrounds", "comp.cfg", files));
    }

    // By file name, whatever way the cfg writes it. One the mode unloads again, or that's always on, isn't the mode's
    [Fact]
    public void AModesPluginsAreTheOnesItLoads()
    {
        var files = new Dictionary<string, string>
        {
            ["server.cfg"] = "css_plugins load AlwaysOn\nexec_after_map_start \"css_plugins load AlsoOn\"",
            ["surf.cfg"] = "exec unload_plugins.cfg\ncss_plugins load \"plugins/disabled/SharpTimer/SharpTimer.dll\"\ncss_plugins load plugins\\disabled\\Tags\\Tags.dll\ncss_plugins start disabled/WeaponSpeed\n"
                + "css_plugins load Gone\nexec_after_delay 1 css_plugins unload Gone\n// css_plugins load Quake\nexec surf_settings.cfg",
            ["surf_settings.cfg"] = "css_plugins load \"plugins/disabled/SharpTimer/SharpTimer.dll\"",
            ["unload_plugins.cfg"] = "css_plugins unload \"MatchZy\"",
        };
        Assert.Equal(new[] { "SharpTimer", "Tags", "WeaponSpeed" }, Read("surf.cfg", files)!.Plugins.Order());
    }

    // CounterStrikeSharp unloads and loads it again, and doesn't load one that isn't loaded
    [Theory]
    [InlineData("reload")]
    [InlineData("restart")]
    public void AReloadedPluginStaysTheModes(string action)
    {
        var files = new Dictionary<string, string> { ["surf.cfg"] = $"css_plugins load plugins/disabled/SharpTimer/SharpTimer.dll\ncss_plugins {action} SharpTimer\ncss_plugins {action} AlwaysOn" };
        Assert.Equal(new[] { "SharpTimer" }, Read("surf.cfg", files)!.Plugins);

        files["surf.cfg"] += "\ncss_plugins stop SharpTimer";
        Assert.Empty(Read("surf.cfg", files)!.Plugins);
    }

    // A mode whose cfg isn't there changes only the map: nothing is known of its rules
    [Fact]
    public void AModeWithoutItsCfgHasNone() => Assert.Null(Read("gone.cfg", new() { ["server.cfg"] = "mp_maxrounds 5" }));

    // Off the game thread nothing may escape: it's logged once, and what was known stays
    [Fact]
    public void AFailedReadIsLoggedOnce()
    {
        var log = new CountingLogger();
        var cfgs = new ModeCfgs(null!, log);
        Assert.Null(cfgs.Of("Casual"));
        cfgs.Read(new() { ("Casual", "casual.cfg"), ("Gone", "gone.cfg") }, path => path == "casual.cfg" ? "mp_maxrounds 15" : null);
        Assert.Equal("15", cfgs.Of("Casual")!.Rules["mp_maxrounds"]);
        Assert.Null(cfgs.Of("Gone"));
        Assert.Equal(0, log.Count);

        for (int i = 0; i < 2; i++)
            cfgs.Read(new() { ("Casual", "casual.cfg") }, _ => throw new IOException("no"));
        Assert.Equal(1, log.Count);
        Assert.Equal("15", cfgs.Of("Casual")!.Rules["mp_maxrounds"]);
    }

    private sealed class CountingLogger : ILogger<ModeCfgs>
    {
        public int Count;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Count++;
    }
}
