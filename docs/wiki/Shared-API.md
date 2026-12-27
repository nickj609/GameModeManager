GameModeManager provides a Shared API for other plugins to manage game modes. Add a reference to `GameModeManager.Shared` in your project using one of the methods below to get started!

1. Install the package using the .NET CLI: `dotnet add package GameModeManager.Shared`.
2. Download the latest release from the [releases](https://github.com/nickj609/GameModeManager/releases) page.
3. Download the source code and build it yourself.

> [!IMPORTANT]
> Version 2.0.0 targets .NET 10 and removes `IRTVApi` (`rtv:api`), because [GG1MapChooser](https://github.com/ssypchenko/GG1MapChooser) now handles RTV. Use its `ggmc:api` capability instead. `State.Maps`, `Modes`, `Settings` and `MapGroups` are now dictionaries. For .NET 8 plugins, stay on package version 1.0.63.
>
> Version 2.1.0 removes `ITimeLimitApi` (`time_limit:api`). If you need it, stay on package version 2.0.0, or [open an issue](https://github.com/nickj609/GameModeManager/issues/new/choose).
>
> Version 2.4.0 adds events (`Events`), value settings, actions, round restore, the next map, votes and setting state. It only adds to the API, so plugins built for 2.1.0 keep working.
>
> Version 2.7.0 adds read-only views of GameModeManager's modes, maps, map groups and settings, and marks the members that hand out GameModeManager's own collections `[Obsolete]`. They keep working until 3.0 removes them: see [Moving to the read-only members](#moving-to-the-read-only-members). Modes, map groups and settings are now equal by value, like maps already were. It only adds to the API, so plugins built for 2.6.0 keep working.

# Interfaces
<details>
<summary>GameModeApi (capability <code>game_mode:api</code>)</summary>

```csharp
// Its lists are read-only views of GameModeManager's own: they always show the current state. Change it through Control.
public interface IGameState
{
    IMap CurrentMap { get; }
    IMode WarmupMode { get; }
    IMode CurrentMode { get; }
    bool WarmupScheduled { get; }

    // By name, in any case
    IReadOnlyDictionary<string, IMap> MapsByName { get; }
    IReadOnlyDictionary<string, IMode> ModesByName { get; }
    IReadOnlyDictionary<string, ISetting> SettingsByName { get; }
    IReadOnlyDictionary<string, IMapGroup> MapGroupsByName { get; }

    [Obsolete] Dictionary<string, IMap> Maps { get; }             // Use MapsByName. Removed in 3.0.
    [Obsolete] Dictionary<string, IMode> Modes { get; }           // Use ModesByName. Removed in 3.0.
    [Obsolete] Dictionary<string, ISetting> Settings { get; }     // Use SettingsByName. Removed in 3.0.
    [Obsolete] Dictionary<string, IMapGroup> MapGroups { get; }   // Use MapGroupsByName. Removed in 3.0.

    // Whether a setting is on now: On, Off, Mixed or Unknown (see the FAQ, "How do I add custom settings?")
    SettingState GetSettingState(ISetting setting);

    // Settings with a choice of values, and the value in effect now (null when it can't be told)
    IReadOnlyList<IValueSetting> ValueSettings { get; }
    string? GetValue(IValueSetting setting);

    // The cfgs in the actions folder
    IReadOnlyList<IGameAction> Actions { get; }

    string? NextMap { get; }        // The map or mode GG1MapChooser changes to next, as players see it
    bool VoteInProgress { get; }    // A GameModeManager vote, or a GG1MapChooser map vote
    bool WarmupRunning { get; }     // GameModeManager's warmup
}

public interface IGameModeControl
{
    void TriggerRotation();
    void ChangeMode(IMode mode);
    void ChangeMap(IMap map, int delay);

    // The map or mode the current one changes to at its end. False while GG1MapChooser's vote is running, the map is
    // already changing or a MatchZy series is on: these pass, so try again later. Also false when GG1MapChooser isn't
    // loaded, the map isn't one of the current mode's, or the mode is the current one or has no maps.
    bool SetNextMap(IMap map);
    bool SetNextMode(IMode mode);

    // Players are told when a change applies (next round, after a restart, next map). One that needs a restart
    // isn't restarted: call RestartMatch when ready. False for a setting hidden from the menus ("// conflicts:" or
    // "// requires:" in its cfg).
    bool SetSetting(ISetting setting, bool enable);
    bool SetValue(IValueSetting setting, string value);   // By the value's label, like "5 minutes"

    void RunAction(IGameAction action);
    bool RestoreRound(int round);   // 1 = the first round of this map; false without a backup, or in warmup
    void RestartMatch();

    // A yes/no vote by GameModeManager's rules (its Votes settings). False when it can't start now; the caller is told why.
    bool StartVote(CCSPlayerController caller, string question, Action onPassed);
}

public interface IWarmupControl
{
    bool ScheduleWarmup(IMode mode);
    void EndWarmup();
}

// Every event runs on the game thread. A handler that throws is logged and skipped.
public interface IGameModeEvents
{
    event Action<IMode, IMode>? ModeChanged;                 // Old mode, new mode
    event Action<string>? MapChanging;                       // The map's name or workshop ID
    event Action<string>? NextMapSet;                        // The next map or mode, as players see it
    event Action<ISetting, bool>? SettingChanged;            // The setting, on or off
    event Action<IValueSetting, string>? ValueSettingChanged; // The setting, the value's label
    event Action<IGameAction>? ActionRun;
    event Action<string, bool, int, int>? VoteFinished;      // Title, passed, yes, no
    event Action<int>? RoundRestored;                        // The round it went back to
    event Action<IMode>? WarmupStarted;                      // The warmup mode
    event Action? WarmupEnded;                               // However it ends: its time, an admin, ready-up, a map or mode change, an unload
}

public interface IGameModeApi
{
    IGameState State { get; }
    IGameModeControl Control { get; }
    IWarmupControl Warmup { get; }
    IGameModeEvents Events { get; }
}
```
</details>

<details>
<summary>Models (<code>GameModeManager.Shared.Models</code>)</summary>

```csharp
// Equal when the name (any case) and workshop ID are. The display name isn't compared.
public interface IMap : IEquatable<IMap>
{
    string Name { get; }          // Like "de_dust2"
    long WorkshopId { get; }      // -1 when it isn't a workshop map
    string DisplayName { get; }   // Like "Dust 2"
    [Obsolete] void Clear();      // Removed in 3.0
}

// Equal when the name (any case) and the maps, in any order, are
public interface IMapGroup
{
    string Name { get; }                      // Like "mg_active"
    IReadOnlySet<IMap> MapSet { get; }
    [Obsolete] HashSet<IMap> Maps { get; }    // Use MapSet. Removed in 3.0.
    [Obsolete] void Clear();                  // Removed in 3.0
}

// Equal when the name and cfg (any case), the default map and the map groups, in any order, are
public interface IMode
{
    string Name { get; }
    string Config { get; }                              // The cfg it runs, like "casual.cfg"
    IMap? DefaultMap { get; }                           // Null: a random one of its maps
    IReadOnlySet<IMap> MapSet { get; }                  // Every map in its map groups
    IReadOnlySet<IMapGroup> MapGroupSet { get; }
    [Obsolete] HashSet<IMap> Maps { get; }              // Use MapSet. Removed in 3.0.
    [Obsolete] HashSet<IMapGroup> MapGroups { get; }    // Use MapGroupSet. Removed in 3.0.
    [Obsolete] void Clear();                            // Removed in 3.0
}

// Equal when the name and cfg files (any case) are. Turn it on or off with Control.SetSetting.
public interface ISetting
{
    string Name { get; }                     // Like "bots", from enable_bots.cfg and disable_bots.cfg
    string Enable { get; [Obsolete] set; }   // The enable cfg's file name. The setter is removed in 3.0.
    string Disable { get; [Obsolete] set; }  // The disable cfg's file name. The setter is removed in 3.0.
    string DisplayName { get; }
    [Obsolete] void Clear();                 // Removed in 3.0
}

// A setting with a choice of values. Set it with Control.SetValue.
public interface IValueSetting
{
    string Name { get; }
    string Group { get; }                  // The settings menu page. "" = the first page
    IReadOnlyList<string> Values { get; }  // The values' labels, like "5 minutes"
}

// A cfg in the actions folder. Run it with Control.RunAction.
public interface IGameAction
{
    string Name { get; }
    string Group { get; }   // The actions menu page. "" = the first page
    string File { get; }    // As exec takes it, like "actions/swap_teams.cfg"
}
```
</details>

# Moving to the read-only members

The members marked `[Obsolete]` hand out GameModeManager's own collections, so a plugin that changes one changes GameModeManager's modes, maps or settings without GameModeManager knowing. They keep working until 3.0, with a compiler warning that names the member to use instead.

| Obsolete (removed in 3.0) | Use instead |
| --- | --- |
| `State.Maps`, `State.Modes`, `State.Settings`, `State.MapGroups` | `State.MapsByName`, `State.ModesByName`, `State.SettingsByName`, `State.MapGroupsByName` |
| `IMode.Maps`, `IMode.MapGroups` | `IMode.MapSet`, `IMode.MapGroupSet` |
| `IMapGroup.Maps` | `IMapGroup.MapSet` |
| The setters of `ISetting.Enable` and `ISetting.Disable` | `Control.SetSetting(setting, true)` to turn a setting on or off |
| `Clear()` on a mode, map group, map or setting | Nothing: GameModeManager's data can't be changed through the API |

Reading code only needs the new name: `TryGetValue`, `ContainsKey`, `Values`, `Count`, `foreach` and LINQ work the same, and lookups by name still ignore case. The new members are views, not copies: they show GameModeManager's changes as they happen, and changing one throws `NotSupportedException`. To change the game, use `Control` (`ChangeMode`, `SetNextMap`, `SetSetting`, ...).

```csharp
// Before
if (_gameModes.State.Modes.TryGetValue("Casual", out IMode? casual))
    Server.PrintToChatAll($"Casual has {casual.Maps.Count} maps");

// After
if (_gameModes.State.ModesByName.TryGetValue("Casual", out IMode? casual))
    Server.PrintToChatAll($"Casual has {casual.MapSet.Count} maps");
```

# Example Usage

```csharp
// Included libraries
using GameModeManager.Shared;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;

// Declare namespace
namespace MyPlugin;

public class MyPlugin : BasePlugin
{
    public override string ModuleName => "MyPlugin";
    public override string ModuleVersion => "1.0.0";

    private readonly PluginCapability<IGameModeApi> GameModeApi = new("game_mode:api");
    private IGameModeApi? _gameModes;

    // Capabilities are ready once all plugins have loaded
    public override void OnAllPluginsLoaded(bool hotReload)
    {
        _gameModes = GameModeApi.Get();
        if (_gameModes == null)
            return;

        // React to changes instead of checking for them
        _gameModes.Events.ModeChanged += OnModeChanged;
        _gameModes.Events.SettingChanged += OnSettingChanged;

        // Read and change things
        if (_gameModes.State.ModesByName.TryGetValue("Casual", out IMode? mode))
            _gameModes.Control.SetNextMode(mode);

        IValueSetting? roundTime = _gameModes.State.ValueSettings.FirstOrDefault(setting => setting.Name == "Round time");
        if (roundTime != null)
            _gameModes.Control.SetValue(roundTime, "5 minutes");
    }

    // Stop listening to every event when this plugin unloads, so GameModeManager doesn't call into it. That takes a named
    // method: a lambda can't be removed again
    public override void Unload(bool hotReload)
    {
        if (_gameModes == null)
            return;
        _gameModes.Events.ModeChanged -= OnModeChanged;
        _gameModes.Events.SettingChanged -= OnSettingChanged;
    }

    private void OnModeChanged(IMode old, IMode current)
    {
        Server.PrintToChatAll($"Mode changed from {old.Name} to {current.Name}");
    }

    private void OnSettingChanged(ISetting setting, bool on)
    {
        Server.PrintToChatAll($"{setting.DisplayName} is now {(on ? "on" : "off")}");
    }
}
```

**When GameModeManager reloads** (`css_plugins reload GameModeManager`, or a new DLL copied in), its events start again with no handlers, and the capability returns a new object (since 2.7.0; before, it went on returning the old one). While GameModeManager is unloaded it returns null. A plugin that must hear every event gets the capability again at each map start and, when it's a different object, subscribes again.
