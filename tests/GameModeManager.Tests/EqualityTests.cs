using GameModeManager.Maps;
using GameModeManager.Modes;
using GameModeManager.Settings;
using GameModeManager.Shared.Models;

namespace GameModeManager.Tests;

// Maps, map groups, modes and settings are equal by value, the same way however they're compared, and equal ones hash the same
public class EqualityTests
{
    // Equal both ways, as IEquatable and as object, with the same hash
    private static void AssertEqualPair<T>(T a, T b) where T : class
    {
        Assert.True(EqualityComparer<T>.Default.Equals(a, b));
        Assert.True(EqualityComparer<T>.Default.Equals(b, a));
        Assert.True(a.Equals((object)b));
        Assert.True(b.Equals((object)a));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    private static void AssertDifferent<T>(T a, T b) where T : class
    {
        Assert.False(EqualityComparer<T>.Default.Equals(a, b));
        Assert.False(EqualityComparer<T>.Default.Equals(b, a));
        Assert.False(a.Equals((object)b));
        Assert.False(b.Equals((object)a));
    }

    private static MapGroup Group(string name, params IMap[] maps) => new(name, maps.ToHashSet());

    // Maps

    [Fact]
    public void MapsWithTheSameNameAndWorkshopIdAreEqual()
    {
        // The display name isn't compared: a map can have a different one in each map group
        AssertEqualPair<IMap>(new Map("de_dust2", "Dust 2"), new Map("DE_DUST2", "Dust II"));
        AssertEqualPair<IMap>(new Map("surf_beginner", 123L, "Beginner"), new Map("surf_beginner", 123L));
    }

    [Fact]
    public void MapsWithAnotherNameOrWorkshopIdDiffer()
    {
        AssertDifferent<IMap>(new Map("de_dust2"), new Map("de_mirage"));
        AssertDifferent<IMap>(new Map("surf_beginner", 123L), new Map("surf_beginner", 456L));
        AssertDifferent<IMap>(new Map("surf_beginner", 123L), new Map("surf_beginner"));
    }

    [Fact]
    public void EqualMapsAreOneKeyInSetsAndDictionaries()
    {
        HashSet<IMap> set = new() { new Map("de_dust2", "Dust 2"), new Map("DE_DUST2", "Dust II") };
        Assert.Single(set);

        Dictionary<IMap, string> pools = new() { [new Map("de_dust2")] = "casual" };
        Assert.Equal("casual", pools[new Map("De_Dust2", "Dust 2")]);

        // A list without a type compares with Equals(object)
        System.Collections.ArrayList objects = new() { new Map("de_dust2") };
        Assert.Equal(0, objects.IndexOf(new Map("DE_DUST2")));
    }

    // Map groups

    [Fact]
    public void MapGroupsWithTheSameMapsInAnyOrderAreEqual()
    {
        // The sets enumerate in the order the maps were added, which used to make these differ
        MapGroup first = Group("mg_active", new Map("de_dust2"), new Map("de_mirage"), new Map("de_nuke"));
        MapGroup second = Group("MG_ACTIVE", new Map("de_nuke"), new Map("DE_MIRAGE"), new Map("de_dust2"));

        AssertEqualPair<IMapGroup>(first, second);
    }

    [Fact]
    public void MapGroupsWithOtherMapsOrNamesDiffer()
    {
        AssertDifferent<IMapGroup>(Group("mg_active", new Map("de_dust2")), Group("mg_active", new Map("de_mirage")));
        AssertDifferent<IMapGroup>(Group("mg_active", new Map("de_dust2")), Group("mg_active", new Map("de_dust2"), new Map("de_mirage")));
        AssertDifferent<IMapGroup>(Group("mg_active", new Map("de_dust2")), Group("mg_hostage", new Map("de_dust2")));
    }

    [Fact]
    public void MapGroupStaysFindableWhenMapsAreAdded()
    {
        // GameModeManager fills a group's maps while it reads gamemodes_server.txt
        MapGroup group = Group("mg_active", new Map("de_dust2"));
        HashSet<IMapGroup> set = new() { group };

        group.Maps.Add(new Map("de_mirage"));

        Assert.Contains(group, set);
        Assert.Single(set);
    }

    [Fact]
    public void EqualMapGroupsAreOneKeyInSetsAndDictionaries()
    {
        HashSet<IMapGroup> set = new() { Group("mg_active", new Map("de_dust2")), Group("mg_active", new Map("de_dust2")) };
        Assert.Single(set);

        Dictionary<IMapGroup, int> counts = new() { [Group("mg_active", new Map("de_dust2"))] = 1 };
        Assert.Contains(Group("MG_Active", new Map("DE_DUST2")), counts);
    }

    // Modes

    // A new mode each time, with its own map group and maps
    private static Mode Casual(string name = "Casual", string config = "casual.cfg", IMap? defaultMap = null, MapGroup? group = null)
    {
        return new Mode(name, config, defaultMap, new HashSet<IMapGroup> { group ?? Group("mg_casual", new Map("de_dust2"), new Map("de_mirage")) });
    }

    [Fact]
    public void ModesWithEqualPartsAreEqual()
    {
        // Separate but equal map groups, maps and default maps, and any case in the name and cfg
        AssertEqualPair<IMode>(Casual(), Casual());
        AssertEqualPair<IMode>(Casual("Casual", "casual.cfg", new Map("de_dust2")), Casual("CASUAL", "Casual.cfg", new Map("DE_DUST2", "Dust 2")));
    }

    [Fact]
    public void ModesCompareEqualThroughTheInterface()
    {
        // IMode.Equals(object) used to compare references, so a separate but equal mode wasn't equal
        IMode current = Casual();
        IMode other = Casual();

        Assert.True(current.Equals(other));
    }

    [Fact]
    public void ModesWithAnotherCfgDefaultMapOrMapGroupsDiffer()
    {
        // A warmup mode can have a game mode's name, but never its cfg
        AssertDifferent<IMode>(Casual("Deathmatch", "dm.cfg"), Casual("Deathmatch", "warmup/dm.cfg"));
        AssertDifferent<IMode>(Casual("Casual"), Casual("Competitive"));
        AssertDifferent<IMode>(Casual(defaultMap: new Map("de_dust2")), Casual(defaultMap: new Map("de_mirage")));
        AssertDifferent<IMode>(Casual(defaultMap: new Map("de_dust2")), Casual(defaultMap: null));
        AssertDifferent<IMode>(Casual(group: Group("mg_a", new Map("de_dust2"))), Casual(group: Group("mg_b", new Map("de_dust2"))));
    }

    [Fact]
    public void EqualModesAreOneKeyInSetsAndDictionaries()
    {
        HashSet<IMode> set = new() { Casual(), Casual() };
        Assert.Single(set);

        Dictionary<IMode, int> rounds = new() { [Casual()] = 3 };
        Assert.Equal(3, rounds[Casual("casual", "CASUAL.cfg")]);

        // What GameModeManager does to skip the current mode
        List<IMode> modes = new() { Casual(), Casual("Competitive", "competitive.cfg") };
        Assert.Single(modes, mode => !mode.Equals(Casual()));
    }

    // Settings

    [Fact]
    public void SettingsWithTheSameNameAndFilesAreEqual()
    {
        AssertEqualPair<ISetting>(new Setting("bots", "enable_bots.cfg", "disable_bots.cfg"), new Setting("BOTS", "Enable_Bots.cfg", "DISABLE_BOTS.cfg"));
    }

    [Fact]
    public void SettingsWithOtherFilesOrNamesDiffer()
    {
        AssertDifferent<ISetting>(new Setting("bots", "enable_bots.cfg", "disable_bots.cfg"), new Setting("bots", "enable_bots.cfg", ""));
        AssertDifferent<ISetting>(new Setting("bots", "enable_bots.cfg", "disable_bots.cfg"), new Setting("ff", "enable_bots.cfg", "disable_bots.cfg"));
    }

    [Fact]
    public void SettingStaysFindableWhenItsFilesAreSet()
    {
        // GameModeManager finds a setting's enable and disable cfgs one at a time while loading
        Setting setting = new("bots");
        HashSet<ISetting> set = new() { setting };

        setting.Enable = "enable_bots.cfg";
        setting.Disable = "disable_bots.cfg";

        Assert.Contains(setting, set);
        Assert.Contains(new Setting("bots", "enable_bots.cfg", "disable_bots.cfg"), set);
    }
}
