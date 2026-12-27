using System.Reflection;
using GameModeManager.Common;
using GameModeManager.Modes;
using GameModeManager.Shared.Models;
using GameModeManager.Warmup;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameModeManager.Tests;

// The plugin's lifecycle (load mid-map, unload, map starts) and the warmup's end: the parts that run without a game server
public class LifecycleTests
{
    // A warmup's end puts back what its cfg set: the names come from the cfg and every cfg it execs, in order, once each
    [Fact]
    public void WarmupCfgNamesIncludeExecedCfgs()
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["warmup/dm.cfg"] = "// name: Deathmatch\nexec settings/bots_dm\nmp_buytime 9999 // all warmup\nmp_t_default_primary \"weapon_ak47\"; mp_ct_default_primary \"weapon_m4a1\"\r\n",
            ["settings/bots_dm.cfg"] = "bot_quota 10\nexec warmup/dm.cfg\nmp_buytime 20\n",
        };
        WarmupSnapshot.CfgNames read = WarmupSnapshot.Read("warmup/dm.cfg", path => files.GetValueOrDefault(path));

        Assert.Equal(new[] { "bot_quota", "mp_buytime", "mp_t_default_primary", "mp_ct_default_primary" }, read.Names);
        Assert.Empty(read.Missing);
    }

    // Comments end a line, but not inside quotes; commands are in the names too (only ConVars are kept, on the server)
    [Fact]
    public void WarmupCfgCommentsAndQuotes()
    {
        WarmupSnapshot.CfgNames read = WarmupSnapshot.Read("w.cfg", _ => "sv_downloadurl \"http://example.invalid/maps\"; mp_x 1\n// mp_commented 1\n  \tcss_plugins load \"a.dll\"\nmp_free_armor 2//no space\n");

        Assert.Equal(new[] { "sv_downloadurl", "mp_x", "css_plugins", "mp_free_armor" }, read.Names);
    }

    // A cfg that isn't on disk is reported: the top cfg (nothing known), or the game's gamemode cfg, which is in its VPK on a
    // server. That one still has its names, the stock list's, where it runs; it runs again as well (Restore)
    [Fact]
    public void WarmupCfgMissingFilesAreReported()
    {
        WarmupSnapshot.CfgNames read = WarmupSnapshot.Read("warmup\\dm", path => path == "warmup/dm.cfg" ? "mp_buytime 9999\nexec gamemode_deathmatch.cfg\nexec \"unload_plugins\"\nmp_x 1" : null);

        Assert.Equal(new[] { "gamemode_deathmatch.cfg", "unload_plugins.cfg" }, read.Missing);
        Assert.Equal(new[] { "mp_buytime" }.Concat(WarmupSnapshot.StockGameModeConVars.Where(name => name != "mp_buytime")).Append("mp_x"), read.Names);
        Assert.Equal(new[] { "missing.cfg" }, WarmupSnapshot.Read("missing.cfg", _ => null).Missing);
        Assert.Empty(WarmupSnapshot.Read("gamemode_casual.cfg", _ => null).Names);   // As the warmup's own cfg: nothing known
    }

    // A loose gamemode cfg (a server's own) is read as it is
    [Fact]
    public void WarmupCfgReadsALooseGameModeCfg()
    {
        WarmupSnapshot.CfgNames read = WarmupSnapshot.Read("w.cfg", path => path == "w.cfg" ? "exec gamemode_casual" : path == "gamemode_casual.cfg" ? "mp_y 1" : null);

        Assert.Equal(new[] { "mp_y" }, read.Names);
        Assert.Empty(read.Missing);
    }

    // Valve's stock gamemode cfgs' ConVars, kept in one list: names only, each once, and what the deathmatch one sets for the
    // whole map among them (its time limit, rounds and bots stayed after the warmup)
    [Fact]
    public void StockGameModeConVarsAreNames()
    {
        string[] names = WarmupSnapshot.StockGameModeConVars;
        Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, name => Assert.Matches("^[a-z0-9_]+$", name));
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        foreach (string name in new[] { "mp_timelimit", "mp_maxrounds", "mp_roundtime", "bot_quota", "mp_teammates_are_enemies", "mp_respawn_on_death_t", "mp_ct_default_primary", "sv_infinite_ammo" })
            Assert.Contains(name, names);
        Assert.DoesNotContain("exec", names);
    }

    // The bundled deathmatch warmup runs Valve's gamemode_deathmatch.cfg, which isn't a loose file on a server: its ConVars
    // are snapshotted all the same
    [Fact]
    public void DeathmatchWarmupCoversTheGamesDeathmatchCfg()
    {
        WarmupSnapshot.CfgNames read = ReadBundled("warmup/dm.cfg");

        Assert.Contains("gamemode_deathmatch.cfg", read.Missing);
        Assert.Contains("mp_timelimit", read.Names);
        Assert.Contains("mp_maxrounds", read.Names);
        Assert.Contains("mp_respawn_on_death_ct", read.Names);
    }

    // What ends the game's warmup as GameModeManager's ends: an unload ends it without restarting the match; a map or mode
    // change leaves it to the map
    [Fact]
    public void GameWarmupEndsAsGameModeManagersDoes()
    {
        Assert.Equal("mp_restartgame 1; mp_warmup_end", WarmupManager.GameWarmupEnd(WarmupEnd.Finished));
        Assert.Equal("mp_warmup_end", WarmupManager.GameWarmupEnd(WarmupEnd.Unload));
        Assert.Null(WarmupManager.GameWarmupEnd(WarmupEnd.MapChange));
        Assert.Null(WarmupManager.GameWarmupEnd(WarmupEnd.ModeChange));
    }

    // Every bundled warmup cfg reads, and sets the primary it gives (or clears): its end puts back the mode's, so the warmup's
    // rifle (dm), AWP or scout doesn't carry into the match
    [Theory]
    [InlineData("dm.cfg")]
    [InlineData("awp_only.cfg")]
    [InlineData("scoutz_only.cfg")]
    [InlineData("deagle_only.cfg")]
    [InlineData("pistols_only.cfg")]
    [InlineData("knives_only.cfg")]
    public void BundledWarmupCfgsPutTheirPrimaryBack(string file)
    {
        WarmupSnapshot.CfgNames read = ReadBundled($"warmup/{file}");

        Assert.DoesNotContain($"warmup/{file}", read.Missing);
        Assert.Contains("mp_t_default_primary", read.Names);
        Assert.Contains("mp_ct_default_primary", read.Names);
    }

    // The deathmatch warmup's buy time and free-for-all go back too, whatever server.cfg sets
    [Fact]
    public void DeathmatchWarmupSettingsGoBack()
    {
        List<string> names = ReadBundled("warmup/dm.cfg").Names;
        Assert.Contains("mp_buytime", names);
        Assert.Contains("mp_teammates_are_enemies", names);
        Assert.Contains("bot_quota", names);
    }

    private static WarmupSnapshot.CfgNames ReadBundled(string cfg)
    {
        string folder = BundleCfg();
        return WarmupSnapshot.Read(cfg, path => File.Exists(Path.Combine(folder, path)) ? File.ReadAllText(Path.Combine(folder, path)) : null);
    }

    // One service that throws at a map start no longer skips the rest (one of them resets the map change flags)
    [Fact]
    public void OneServiceFailingDoesNotStopTheOthers()
    {
        List<string> ran = new();
        string[] services = { "first", "broken", "last" };
        DependencyManager<Plugin, Config>.Each(services, service =>
        {
            if (service == "broken")
                throw new InvalidOperationException("broken");
            ran.Add(service);
        }, "starting de_dust2", NullLogger.Instance);

        Assert.Equal(new[] { "first", "last" }, ran);
    }

    // The mode survives a reload on the same map, and only there
    [Fact]
    public void ReloadStateRoundTrips()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gmm-reload-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "data", "reload-state.json");
        try
        {
            DateTime now = new(2026, 12, 24, 18, 0, 0, DateTimeKind.Utc);
            new ReloadState { Map = "surf_beginner", SavedUtc = now, Mode = "Surf", RecentModes = new() { "Casual" }, MapRotations = 3, RtvInMode = false, WarmupScheduled = true, WarmupMode = "Random" }
                .Save(path, NullLogger.Instance);

            ReloadState? read = ReloadState.Read(path, NullLogger.Instance);
            Assert.NotNull(read);
            Assert.Equal("Surf", read.Mode);
            Assert.Equal(new[] { "Casual" }, read.RecentModes);
            Assert.Equal(3, read.MapRotations);
            Assert.False(read.RtvInMode);
            Assert.True(read.WarmupScheduled);
            Assert.Equal("Random", read.WarmupMode);
            Assert.False(File.Exists(path + ".tmp"));

            Assert.True(read.AppliesTo("SURF_BEGINNER", now.AddSeconds(5)));
            Assert.False(read.AppliesTo("de_dust2", now.AddSeconds(5)));     // Another map since
            Assert.False(read.AppliesTo("surf_beginner", now.AddHours(2)));  // Long ago
            Assert.False(read.AppliesTo("surf_beginner", now.AddHours(-1))); // A clock that went back

            ReloadState.Delete(path);
            Assert.Null(ReloadState.Read(path, NullLogger.Instance));
            ReloadState.Delete(path); // Nothing there: no error
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    // Map rotation, the warmup's MinPlayers and Ready, store agents' legs, and the time limit survive the reload too
    [Fact]
    public void ReloadStateKeepsRotationWarmupAndTimeLimit()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gmm-reload-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "reload-state.json");
        try
        {
            new ReloadState
            {
                Map = "de_dust2", Mode = "Casual",
                RotationsEnabled = new(false, true),
                WarmupMinPlayers = new(4, 0),
                WarmupReady = new(true, false),
                WarmupReadyPercent = new(80, 100),
                MapVoteAuto = false,
                MapVoteExtend = true,
                StoreLegsHidden = true,
                TimeLimit = new() { Enabled = true, Custom = true, Duration = 600, StartTime = 120.5f, Offset = 30, SavedTimeLimit = 20, WrittenTimeLimit = 10.5f }
            }.Save(path, NullLogger.Instance);

            ReloadState read = ReloadState.Read(path, NullLogger.Instance)!;
            Assert.Equal(new ReloadState.Kept<bool>(false, true), read.RotationsEnabled);
            Assert.Equal(new ReloadState.Kept<int>(4, 0), read.WarmupMinPlayers);
            Assert.Equal(new ReloadState.Kept<bool>(true, false), read.WarmupReady);
            Assert.Equal(new ReloadState.Kept<int>(80, 100), read.WarmupReadyPercent);
            Assert.False(read.MapVoteAuto);
            Assert.True(read.MapVoteExtend);
            Assert.True(read.StoreLegsHidden);
            ReloadState.TimeLimitSave limit = read.TimeLimit!;
            Assert.True(limit.Enabled && limit.Custom);
            Assert.Equal((600f, 120.5f, 30f, 20f, 10.5f), (limit.Duration, limit.StartTime, limit.Offset, limit.SavedTimeLimit!.Value, limit.WrittenTimeLimit));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    // A file from before they were kept leaves them as the config has them
    [Fact]
    public void AnOlderReloadStateKeepsNothingMore()
    {
        string path = Path.Combine(Path.GetTempPath(), "gmm-reload-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """{ "Map": "de_dust2", "Mode": "Casual", "MapRotations": 2 }""");
            ReloadState read = ReloadState.Read(path, NullLogger.Instance)!;
            Assert.Equal(2, read.MapRotations);
            Assert.Null(read.RotationsEnabled);
            Assert.Null(read.WarmupMinPlayers);
            Assert.Null(read.MapVoteAuto);
            Assert.Null(read.MapVoteExtend);
            Assert.False(read.StoreLegsHidden);
            Assert.Null(read.TimeLimit);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // What was set this map stays, unless the reload brings a changed config, which wins (the usual way to apply one)
    [Fact]
    public void AKeptValueGivesWayToAChangedConfig()
    {
        var minPlayers = new ReloadState.Kept<int>(4, 0);
        Assert.Equal(4, minPlayers.For(0));
        Assert.Equal(2, minPlayers.For(2));
        var rotation = new ReloadState.Kept<bool>(false, true);
        Assert.False(rotation.For(true));
        Assert.False(rotation.For(false));
        Assert.True(new ReloadState.Kept<bool>(true, true).For(true));
    }

    // A custom time limit ends when it would have, on the map's own clock
    [Theory]
    [InlineData(100f, 600f, 400f, 300f)]   // 300 s in, 300 left
    [InlineData(100f, 600f, 700f, 0f)]     // Ran out while unloaded
    [InlineData(100f, 600f, 50f, 0f)]      // A clock behind its start: not this map's
    [InlineData(100f, 600f, 100f, 600f)]
    public void ATimeLimitCarriesOnWhereItWas(float start, float duration, float now, float left) =>
        Assert.Equal(left, new ReloadState.TimeLimitSave { Enabled = true, Custom = true, StartTime = start, Duration = duration }.SecondsLeft(now));

    [Fact]
    public void ReloadStateFindsOnlyAModeThisServerHas()
    {
        IMode surf = new Mode("Surf", "surf.cfg", new HashSet<IMapGroup>());
        var modes = new Dictionary<string, IMode>(StringComparer.OrdinalIgnoreCase) { ["Surf"] = surf };

        Assert.Same(surf, new ReloadState { Mode = "surf" }.FindMode(modes));
        Assert.Null(new ReloadState { Mode = "Bhop" }.FindMode(modes));
    }

    [Fact]
    public void ReloadStateIgnoresAnUnreadableFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "gmm-reload-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{ not json");
            Assert.Null(ReloadState.Read(path, NullLogger.Instance));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Services get each other through their constructors: one that needed itself, even through others, would stop the plugin
    // loading. ServerManager now needs WarmupManager, and VoteService ServerManager.
    [Fact]
    public void NoServiceNeedsItselfToBeMade()
    {
        Type dependency = typeof(IPluginDependency<Plugin, Config>);
        List<Type> services = typeof(Plugin).Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && dependency.IsAssignableFrom(t)).ToList();
        Dictionary<Type, List<Type>> needs = services.Append(typeof(Plugin)).ToDictionary(t => t, t => Needs(t, services));
        // DependencyManager is made by making every service (DependencyManager.AddIt)
        needs[typeof(DependencyManager<Plugin, Config>)] = services;

        var done = new HashSet<Type>();
        foreach (Type start in needs.Keys)
        {
            List<Type>? cycle = Cycle(start, needs, new List<Type>(), done);
            Assert.True(cycle == null, $"A constructor loop: {string.Join(" -> ", cycle?.Select(t => t.Name) ?? Array.Empty<string>())}");
        }
    }

    private static List<Type> Needs(Type type, List<Type> services)
    {
        ConstructorInfo? constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        return constructor?.GetParameters().Select(p => p.ParameterType)
            .Where(t => services.Contains(t) || t == typeof(DependencyManager<Plugin, Config>)).ToList() ?? new List<Type>();
    }

    // A path back to a type already on it, or null. done: types already searched, with no loop from them.
    private static List<Type>? Cycle(Type type, Dictionary<Type, List<Type>> needs, List<Type> path, HashSet<Type> done)
    {
        if (path.Contains(type))
            return path.SkipWhile(t => t != type).Append(type).ToList();
        if (done.Contains(type) || !needs.TryGetValue(type, out List<Type>? next))
            return null;

        path.Add(type);
        foreach (Type needed in next)
            if (Cycle(needed, needs, path, done) is List<Type> cycle)
                return cycle;
        path.RemoveAt(path.Count - 1);
        done.Add(type);
        return null;
    }

    // The bundle's csgo/cfg, above this test run's folder
    private static string BundleCfg()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "bundle", "csgo", "cfg");
            if (Directory.Exists(path))
                return path;
        }
        throw new DirectoryNotFoundException("No bundle/csgo/cfg above the tests' folder");
    }
}
