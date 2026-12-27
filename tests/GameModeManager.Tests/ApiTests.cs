using System.Reflection;
using GameModeManager.Maps;
using GameModeManager.Modes;
using GameModeManager.Shared;
using GameModeManager.Shared.Models;

namespace GameModeManager.Tests;

// The game_mode:api contract: other plugins get read-only views of GameModeManager's state, and the old writable members
// keep working, marked obsolete, until 3.0
public class ApiTests
{
    private static readonly IMap Dust2 = new Map("de_dust2", "Dust 2");
    private static readonly IMap Mirage = new Map("de_mirage", "Mirage");

    // The members marked obsolete, as "Interface.Member" ("Interface.Member.set" for a setter)
    private static readonly string[] ObsoleteNames =
    {
        "IGameState.Maps", "IGameState.Modes", "IGameState.Settings", "IGameState.MapGroups",
        "IMode.Maps", "IMode.MapGroups", "IMode.Clear",
        "IMapGroup.Maps", "IMapGroup.Clear",
        "IMap.Clear",
        "ISetting.Enable.set", "ISetting.Disable.set", "ISetting.Clear"
    };

    private static IEnumerable<(Type Type, string Name, ObsoleteAttribute Attribute)> ObsoleteMembers()
    {
        foreach (Type type in typeof(IGameModeApi).Assembly.GetExportedTypes().Where(type => type.IsInterface))
        {
            // Accessors are checked through their property
            foreach (MemberInfo member in type.GetMembers().Where(member => member is not MethodInfo { IsSpecialName: true }))
            {
                if (member.GetCustomAttribute<ObsoleteAttribute>() is { } attribute)
                    yield return (type, $"{type.Name}.{member.Name}", attribute);
                if (member is PropertyInfo { SetMethod: { } setter } && setter.GetCustomAttribute<ObsoleteAttribute>() is { } setterAttribute)
                    yield return (type, $"{type.Name}.{member.Name}.set", setterAttribute);
            }
        }
    }

    [Fact]
    public void OnlyTheWritableMembersAreObsolete()
    {
        Assert.Equal(ObsoleteNames.Order(), ObsoleteMembers().Select(member => member.Name).Order());
    }

    [Fact]
    public void ObsoleteMembersSayWhatToUseAndWhenTheyGo()
    {
        foreach (var (type, _, attribute) in ObsoleteMembers())
        {
            Assert.Contains("removed in 3.0", attribute.Message, StringComparison.OrdinalIgnoreCase);

            // "Use X. ...": X is a read-only member of the same interface
            if (attribute.Message!.StartsWith("Use "))
            {
                string replacement = attribute.Message[4..attribute.Message.IndexOf('.')];
                PropertyInfo? property = type.GetProperty(replacement);
                Assert.NotNull(property);
                Assert.Null(property.GetCustomAttribute<ObsoleteAttribute>());
                Assert.Null(property.SetMethod);
                Assert.StartsWith("IReadOnly", property.PropertyType.Name);
            }
        }
    }

    // Plugins built for an older version keep loading: the old members are still there, unchanged
    [Fact]
    public void OldMembersKeepTheirTypes()
    {
        Assert.Equal(typeof(Dictionary<string, IMap>), typeof(IGameState).GetProperty("Maps")!.PropertyType);
        Assert.Equal(typeof(Dictionary<string, IMode>), typeof(IGameState).GetProperty("Modes")!.PropertyType);
        Assert.Equal(typeof(Dictionary<string, ISetting>), typeof(IGameState).GetProperty("Settings")!.PropertyType);
        Assert.Equal(typeof(Dictionary<string, IMapGroup>), typeof(IGameState).GetProperty("MapGroups")!.PropertyType);
        Assert.Equal(typeof(HashSet<IMap>), typeof(IMode).GetProperty("Maps")!.PropertyType);
        Assert.Equal(typeof(HashSet<IMapGroup>), typeof(IMode).GetProperty("MapGroups")!.PropertyType);
        Assert.Equal(typeof(HashSet<IMap>), typeof(IMapGroup).GetProperty("Maps")!.PropertyType);
        Assert.NotNull(typeof(ISetting).GetProperty("Enable")!.SetMethod);
        Assert.NotNull(typeof(ISetting).GetProperty("Disable")!.SetMethod);
        foreach (Type type in new[] { typeof(IMode), typeof(IMapGroup), typeof(IMap), typeof(ISetting) })
            Assert.NotNull(type.GetMethod("Clear", Type.EmptyTypes));
    }

    [Fact]
    public void NewMembersAreReadOnlyTypes()
    {
        Assert.Equal(typeof(IReadOnlyDictionary<string, IMap>), typeof(IGameState).GetProperty(nameof(IGameState.MapsByName))!.PropertyType);
        Assert.Equal(typeof(IReadOnlyDictionary<string, IMode>), typeof(IGameState).GetProperty(nameof(IGameState.ModesByName))!.PropertyType);
        Assert.Equal(typeof(IReadOnlyDictionary<string, ISetting>), typeof(IGameState).GetProperty(nameof(IGameState.SettingsByName))!.PropertyType);
        Assert.Equal(typeof(IReadOnlyDictionary<string, IMapGroup>), typeof(IGameState).GetProperty(nameof(IGameState.MapGroupsByName))!.PropertyType);
        Assert.Equal(typeof(IReadOnlySet<IMap>), typeof(IMode).GetProperty(nameof(IMode.MapSet))!.PropertyType);
        Assert.Equal(typeof(IReadOnlySet<IMapGroup>), typeof(IMode).GetProperty(nameof(IMode.MapGroupSet))!.PropertyType);
        Assert.Equal(typeof(IReadOnlySet<IMap>), typeof(IMapGroup).GetProperty(nameof(IMapGroup.MapSet))!.PropertyType);
    }

    // Changing a view throws, and it can't be cast back to GameModeManager's own set
    private static void AssertReadOnly<T>(IReadOnlySet<T> view, T item)
    {
        Assert.IsNotType<HashSet<T>>(view);
        ICollection<T> collection = Assert.IsAssignableFrom<ICollection<T>>(view);
        Assert.True(collection.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => collection.Add(item));
        Assert.Throws<NotSupportedException>(() => collection.Clear());
    }

    [Fact]
    public void ModeAndMapGroupViewsCantBeChanged()
    {
        MapGroup group = new("mg_active", new HashSet<IMap> { Dust2 });
        IMode mode = new Mode("Casual", "casual.cfg", new HashSet<IMapGroup> { group });

        AssertReadOnly(mode.MapSet, Mirage);
        AssertReadOnly(mode.MapGroupSet, new MapGroup("mg_other"));
        AssertReadOnly(((IMapGroup)group).MapSet, Mirage);
        Assert.Single(group.Maps);
    }

    [Fact]
    public void ModeAndMapGroupViewsShowLaterChanges()
    {
        MapGroup group = new("mg_active", new HashSet<IMap> { Dust2 });
        Mode mode = new("Casual", "casual.cfg", new HashSet<IMapGroup> { group });
        IReadOnlySet<IMap> groupMaps = ((IMapGroup)group).MapSet;
        IReadOnlySet<IMap> modeMaps = ((IMode)mode).MapSet;

        group.Maps.Add(Mirage);
        mode.Maps.Add(Mirage);

        Assert.Contains(Mirage, groupMaps);
        Assert.Contains(Mirage, modeMaps);
        Assert.Equal(2, modeMaps.Count);
    }

    // Types built for an older version have only the old members: the interface's defaults make views of them

    private class OldMode : IMode
    {
        public string Name => "Casual";
        public string Config => "casual.cfg";
        public IMap? DefaultMap => null;
        public HashSet<IMap> Maps { get; } = new() { Dust2 };
        public HashSet<IMapGroup> MapGroups { get; } = new();
        public void Clear() { }
    }

    private class OldState : IGameState
    {
        public IMap CurrentMap => Dust2;
        public IMode WarmupMode => new OldMode();
        public IMode CurrentMode => new OldMode();
        public bool WarmupScheduled => false;
        public Dictionary<string, IMap> Maps { get; } = new(StringComparer.OrdinalIgnoreCase) { ["de_dust2"] = Dust2 };
        public Dictionary<string, IMode> Modes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ISetting> Settings { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, IMapGroup> MapGroups { get; } = new(StringComparer.OrdinalIgnoreCase);
        public SettingState GetSettingState(ISetting setting) => SettingState.Unknown;
        public IReadOnlyList<IValueSetting> ValueSettings => Array.Empty<IValueSetting>();
        public string? GetValue(IValueSetting setting) => null;
        public IReadOnlyList<IGameAction> Actions => Array.Empty<IGameAction>();
        public string? NextMap => null;
        public bool VoteInProgress => false;
        public bool WarmupRunning => false;
    }

    [Fact]
    public void DefaultsMakeViewsOfAnOlderModesSets()
    {
        OldMode old = new();
        IMode mode = old;

        old.Maps.Add(Mirage);

        Assert.Equal(2, mode.MapSet.Count);
        AssertReadOnly(mode.MapSet, Mirage);
        Assert.Empty(mode.MapGroupSet);
    }

    [Fact]
    public void DefaultsMakeViewsOfAnOlderStatesDictionaries()
    {
        OldState old = new();
        IGameState state = old;

        old.Modes["Casual"] = new OldMode();

        // Live, read-only, and the dictionary's own rules for names still apply
        Assert.Same(Dust2, state.MapsByName["DE_DUST2"]);
        Assert.Contains("casual", state.ModesByName);
        Assert.Empty(state.SettingsByName);
        Assert.Empty(state.MapGroupsByName);
        IDictionary<string, IMap> maps = Assert.IsAssignableFrom<IDictionary<string, IMap>>(state.MapsByName);
        Assert.Throws<NotSupportedException>(() => maps.Add("de_mirage", Mirage));
        Assert.Throws<NotSupportedException>(() => maps.Remove("de_dust2"));
    }
}
