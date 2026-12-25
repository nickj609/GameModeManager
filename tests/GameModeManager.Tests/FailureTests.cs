using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using CounterStrikeSharp.API.Modules.Commands;
using GameModeManager.Common;
using GameModeManager.Integrations.GG1MapChooser;
using GameModeManager.Maps;
using GameModeManager.Modes;
using GameModeManager.Votes;
using GameModeManager.Warmup;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameModeManager.Tests;

// When something is missing, broken or loaded twice: the cases that work until they don't
public class FailureTests
{
    private static readonly string Repo = FindRepo();
    private static readonly string Cfg = Path.Combine(Repo, "bundle", "csgo", "cfg");

    private static string FindRepo()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "GameModeManager.sln")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new DirectoryNotFoundException("GameModeManager.sln");
    }

    // CounterStrikeSharp's own Get() throws when no plugin registered the capability: GG1MapChooser failing to load took
    // !mode, rotation, votes and the panel with it
    [Fact]
    public void ACapabilityNobodyRegisteredIsNull()
    {
        var capability = new PluginCapability<object>("test:nobody");
        Assert.Throws<KeyNotFoundException>(() => capability.Get());
        Assert.Null(PluginBinding.Capability(capability));
        Assert.Null(PluginBinding.Capability(null));
    }

    // A reloaded plugin registers beside its dead copy, and Get() goes on answering with that one
    [Fact]
    public void AReloadedPluginsNewCopyIsUsed()
    {
        var capability = new PluginCapability<object>("test:reloaded");
        object old = new(), current = new();
        Capabilities.RegisterPluginCapability(capability, () => old);
        Assert.Same(old, PluginBinding.Capability(capability));
        Capabilities.RegisterPluginCapability(capability, () => current);
        Assert.Same(old, capability.Get());
        Assert.Same(current, PluginBinding.Capability(capability));
    }

    // So GameModeManager takes its own API out as it unloads: nothing in between, then the new copy, from Get() as well
    [Fact]
    public void AnUnloadedApiIsntGivenOut()
    {
        var capability = new PluginCapability<object>("test:withdrawn");
        object old = new(), current = new();
        PluginBinding.Withdraw(capability);   // The first load: nobody registered it yet
        Capabilities.RegisterPluginCapability(capability, () => old);
        PluginBinding.Withdraw(capability);
        Assert.Null(capability.Get());
        Capabilities.RegisterPluginCapability(capability, () => current);
        Assert.Same(current, capability.Get());
    }

    // CounterStrikeSharp keeps listeners by their handler, and two of the same method are equal
    [Fact]
    public void EveryListenerHasItsOwnHandler()
    {
        CommandInfo.CommandListenerCallback one = Handler, two = Handler;
        Assert.Equal(one, two);
        Assert.NotEqual(CommandListeners.Own(one), CommandListeners.Own(two));
        Assert.Equal(HookResult.Handled, CommandListeners.Own(one)(null, null!));
    }

    private static HookResult Handler(CCSPlayerController? player, CommandInfo command) => HookResult.Handled;

    // So nothing goes back to AddCommandListener. The panel agent has a method for each of its two, and removes them itself.
    [Fact]
    public void ListenersGoThroughListen()
    {
        string source = Path.Combine(Repo, "src", "GameModeManager");
        Assert.Empty(Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && Path.GetFileName(file) is not ("CommandListeners.cs" or "PanelAgent.cs"))
            .Where(file => File.ReadAllText(file).Contains("AddCommandListener(")).Select(Path.GetFileName));
    }

    // A comment inside a "maps" block stopped every mode from loading
    [Fact]
    public void TheMapGroupFileMayHaveComments()
    {
        List<MapGroupFile.Group>? groups = MapGroupFile.Parse("""
            "GameModes_Server.txt"
            {
                "mapgroups"
                {
                    // Active maps
                    "mg_active"
                    {
                        "maps"
                        {
                            // Not Vertigo
                            "de_dust2" "Dust II"
                            "workshop/3070290240/awp_lego" ""
                        }
                    }
                    "mg_empty" { "name" "mg_empty" }
                }
            }
            """);

        Assert.Equal(new[] { "mg_active", "mg_empty" }, groups!.Select(g => g.Name));
        Assert.Equal(new[] { ("de_dust2", "Dust II"), ("workshop/3070290240/awp_lego", "") }, groups![0].Maps);
        Assert.Null(groups[1].Maps);
    }

    // A typo is an error for the load to stop at, never an empty list
    [Theory]
    [InlineData("\"a\" { \"mapgroups\" { \"mg\" { \"maps\" { \"de_dust2\" \"Dust II\" } }")]
    [InlineData("\"a\" { \"mapgroups\" { \"mg\" { \"maps\" { \"de_dust2\" } } } }")]
    public void AMapGroupFileWithATypoThrows(string content) => Assert.ThrowsAny<Exception>(() => MapGroupFile.Parse(content));

    [Fact]
    public void AMapGroupFileWithoutMapGroupsIsNull() => Assert.Null(MapGroupFile.Parse("\"a\" { \"gameTypes\" { } }"));

    // The hand-tuned pools were written over with defaults when the file had a typo
    [Fact]
    public void ABrokenPoolFileIsToldFromAMissingOne()
    {
        string file = Path.Combine(Path.GetTempPath(), $"gmm-pools-{Guid.NewGuid():N}.json");
        try
        {
            Assert.Null(MapPools.ReadJson(file, NullLogger.Instance, out bool broken));
            Assert.False(broken);

            foreach (string content in new[] { "{ \"Casual\": { \"de_dust2\": { \"weight\": 5 } }", "[]", "" })
            {
                File.WriteAllText(file, content);
                Assert.Null(MapPools.ReadJson(file, NullLogger.Instance, out broken));
                Assert.True(broken, content);
            }

            Assert.True(MapPools.WriteIfChanged(file, new JsonObject { ["Casual"] = new JsonObject() }, NullLogger.Instance));
            Assert.False(MapPools.WriteIfChanged(file, new JsonObject { ["Casual"] = new JsonObject() }, NullLogger.Instance));
            Assert.NotNull(MapPools.ReadJson(file, NullLogger.Instance, out broken));
            Assert.False(broken);
            Assert.False(File.Exists(file + ".tmp"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    // exec_after_round_start keeps its command over map and mode changes: found through the cfgs a cfg runs
    [Fact]
    public void ACfgsRoundStartCommandIsFound()
    {
        var files = new Dictionary<string, string>
        {
            ["deathmatch_settings.cfg"] = "exec settings/alltalk_on.cfg\nmp_buytime 5",
            ["settings/alltalk_on.cfg"] = "sv_alltalk 1\nexec_after_round_start \"exec settings/alltalk_on.cfg\" // again",
        };
        Assert.Equal("exec settings/alltalk_on.cfg", WarmupSnapshot.Read("deathmatch_settings.cfg", path => files.GetValueOrDefault(path)).RoundStart);
        Assert.Null(WarmupSnapshot.Read("casual_settings.cfg", path => files.GetValueOrDefault(path)).RoundStart);
    }

    // The mode's own command goes back, a leftover is replaced by nothing, and a server that never uses it gets no command
    [Theory]
    [InlineData("exec settings/alltalk_on.cfg", true, "exec settings/alltalk_on.cfg")]
    [InlineData("exec settings/alltalk_on.cfg", false, "exec settings/alltalk_on.cfg")]
    [InlineData(null, true, "echo")]
    [InlineData(null, false, null)]
    public void ALeftoverRoundStartCommandIsCleared(string? own, bool left, string? sent) => Assert.Equal(sent, RoundStartHook.Next(own, left));

    // The bundled cfgs: every cfg they run is there, each setting can be turned off again, and nothing outlives the map
    [Fact]
    public void BundledCfgsAreSound()
    {
        // Kus's server content has these; a server without them skips the line
        string[] optional = { "unload_plugins.cfg", "bots.cfg", "settings/bots_dm.cfg", "custom_deathmatch.cfg" };
        foreach (string path in Directory.GetFiles(Cfg, "*.cfg", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(Cfg, path).Replace('\\', '/');
            foreach (Match exec in Regex.Matches(File.ReadAllText(path), @"^\s*exec\s+""?([^\s""]+)", RegexOptions.Multiline))
            {
                string target = exec.Groups[1].Value;
                Assert.True(target.StartsWith("gamemode_") || optional.Contains(target) || File.Exists(Path.Combine(Cfg, target)), $"{name} runs {target}, which isn't there");
            }
            Assert.Null(WarmupSnapshot.Read(name, relative => File.Exists(Path.Combine(Cfg, relative)) ? File.ReadAllText(Path.Combine(Cfg, relative)) : null).RoundStart);
        }

        string settings = Path.Combine(Cfg, "settings");
        foreach (string enable in Directory.GetFiles(settings, "enable_*.cfg").Select(Path.GetFileName)!)
            Assert.True(File.Exists(Path.Combine(settings, enable.Replace("enable_", "disable_"))), $"{enable} can't be turned off");
    }

    // Buying off sets the money and buy time to 0. On, every one of them was 1: $1 and a second to spend it
    [Fact]
    public void BuyingGivesMoneyAndTimeBack()
    {
        Dictionary<string, int> on = Regex.Matches(File.ReadAllText(Path.Combine(Cfg, "settings", "enable_buying.cfg")), @"^(mp_\w+) (\d+)", RegexOptions.Multiline)
            .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value));
        Assert.True(on["mp_startmoney"] >= 800 && on["mp_maxmoney"] >= 10000 && on["mp_buytime"] >= 15 && on["mp_max_armor"] == 2);
        Assert.Equal(0, on["mp_afterroundmoney"]);
    }

    // Six of ten needed. Five leave: three of the five still here pass it, where the five who left counted as No
    [Theory]
    [InlineData(10, 60, 6)]
    [InlineData(5, 60, 3)]
    [InlineData(3, 51, 2)]
    [InlineData(1, 60, 1)]
    [InlineData(0, 60, 1)]
    public void AVoteNeedsAShareOfThoseHere(int players, int percentage, int needed) => Assert.Equal(needed, VoteService.NeededOf(players, percentage));

    // "Votes": null ended in an error that named nothing
    [Fact]
    public void AnEmptyConfigSettingIsNamed()
    {
        Assert.Null(Config.EmptySetting(new Config(), ""));
        Assert.Equal("Votes", Config.EmptySetting(new Config { Votes = null! }, ""));
        Assert.Equal("Votes.Style", Config.EmptySetting(new Config { Votes = new() { Style = null! } }, ""));
        Assert.Equal("GameModes.List[0].Name", Config.EmptySetting(new Config { GameModes = new() { List = new() { new ModeEntry { Name = null! } } } }, ""));
        Assert.Equal("GameModes.List[0]", Config.EmptySetting(new Config { GameModes = new() { List = new() { null! } } }, ""));
    }
}
