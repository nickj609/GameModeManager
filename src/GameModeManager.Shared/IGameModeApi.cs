// Included libraries
using CounterStrikeSharp.API.Core;
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Shared;

// Define interfaces
/// <summary>
/// What GameModeManager knows now. Read it on the game thread. Its lists are read-only views of GameModeManager's own: they
/// always show the current state, and changes go through <see cref="IGameModeControl"/>.
/// </summary>
public interface IGameState
{
    /// <summary>The map that's loaded.</summary>
    IMap CurrentMap { get; }

    /// <summary>The mode GameModeManager's warmup runs.</summary>
    IMode WarmupMode { get; }

    /// <summary>The mode that's running.</summary>
    IMode CurrentMode { get; }

    /// <summary>GameModeManager's warmup is scheduled (see <see cref="IWarmupControl.ScheduleWarmup"/>).</summary>
    bool WarmupScheduled { get; }

    // The defaults read the old members, so a type built for an older version still loads
#pragma warning disable CS0618
    /// <summary>Every map, by name (any case). A read-only view that always shows GameModeManager's current list.</summary>
    IReadOnlyDictionary<string, IMap> MapsByName => Maps.AsReadOnly();

    /// <summary>Every mode, by name (any case). A read-only view that always shows GameModeManager's current list.</summary>
    IReadOnlyDictionary<string, IMode> ModesByName => Modes.AsReadOnly();

    /// <summary>Every on/off setting, by name (any case). A read-only view that always shows GameModeManager's current list.</summary>
    IReadOnlyDictionary<string, ISetting> SettingsByName => Settings.AsReadOnly();

    /// <summary>Every map group, by name (any case). A read-only view that always shows GameModeManager's current list.</summary>
    IReadOnlyDictionary<string, IMapGroup> MapGroupsByName => MapGroups.AsReadOnly();
#pragma warning restore CS0618

    /// <summary>Every map, by name. It's GameModeManager's own dictionary, so changing it changes GameModeManager's maps.</summary>
    [Obsolete("Use MapsByName. Removed in 3.0.")]
    Dictionary<string, IMap> Maps { get; }

    /// <summary>Every mode, by name. It's GameModeManager's own dictionary, so changing it changes GameModeManager's modes.</summary>
    [Obsolete("Use ModesByName. Removed in 3.0.")]
    Dictionary<string, IMode> Modes { get; }

    /// <summary>Every on/off setting, by name. It's GameModeManager's own dictionary, so changing it changes GameModeManager's settings.</summary>
    [Obsolete("Use SettingsByName. Removed in 3.0.")]
    Dictionary<string, ISetting> Settings { get; }

    /// <summary>Every map group, by name. It's GameModeManager's own dictionary, so changing it changes GameModeManager's map groups.</summary>
    [Obsolete("Use MapGroupsByName. Removed in 3.0.")]
    Dictionary<string, IMapGroup> MapGroups { get; }

    /// <summary>Whether a setting is on now, read from the server (its cfg files compared with the ConVars and plugins they change).</summary>
    SettingState GetSettingState(ISetting setting);

    /// <summary>Settings with a choice of values.</summary>
    IReadOnlyList<IValueSetting> ValueSettings { get; }

    /// <summary>The value in effect now, by its label. Null when it can't be told.</summary>
    string? GetValue(IValueSetting setting);

    /// <summary>The cfgs in the actions folder.</summary>
    IReadOnlyList<IGameAction> Actions { get; }

    /// <summary>The map or mode GG1MapChooser changes to next, as players see it. Null when there's none yet.</summary>
    string? NextMap { get; }

    /// <summary>A GameModeManager vote, or a GG1MapChooser map vote, is running.</summary>
    bool VoteInProgress { get; }

    /// <summary>GameModeManager's warmup is running.</summary>
    bool WarmupRunning { get; }
}

/// <summary>Changes the game through GameModeManager, like its own menus and commands do. Call it on the game thread.</summary>
public interface IGameModeControl
{
    /// <summary>Ends the map the way GameModeManager's rotation does: the next map, or a new mode when one is due. Does nothing while rotation is off.</summary>
    void TriggerRotation();

    /// <summary>Changes to the mode after GameModeManager's countdown: its cfg, then its default map or a random one of its maps.</summary>
    void ChangeMode(IMode mode);

    /// <summary>Changes to the map after a countdown of this many seconds (0 = now).</summary>
    void ChangeMap(IMap map, int delay);

    /// <summary>
    /// The map the current one changes to at its end. False when it isn't one of the current mode's maps, GG1MapChooser isn't
    /// loaded, its vote is running, the map is already changing, or a MatchZy series is on (MatchZy picks the maps). Only the
    /// last three pass by themselves.
    /// </summary>
    bool SetNextMap(IMap map);

    /// <summary>
    /// The mode the current map changes to at its end. False when it's the current mode or has no maps, GG1MapChooser isn't
    /// loaded, its vote is running, the map is already changing, or a MatchZy series is on (MatchZy picks the maps). Only the
    /// last three pass by themselves.
    /// </summary>
    bool SetNextMode(IMode mode);

    /// <summary>
    /// Turns a setting on or off. Players are told, like an admin's change. A setting that applies after a restart is applied,
    /// not restarted: call <see cref="RestartMatch"/> when ready.
    /// </summary>
    bool SetSetting(ISetting setting, bool enable);

    /// <summary>Sets a value setting to one of its values, by label (like "5 minutes"). Players are told, like an admin's change.</summary>
    bool SetValue(IValueSetting setting, string value);

    /// <summary>Runs an action's cfg.</summary>
    void RunAction(IGameAction action);

    /// <summary>
    /// Goes back to the start of a round of this map (1 = the first round), from the game's round backups. False when there's
    /// no backup for it, or in warmup.
    /// </summary>
    bool RestoreRound(int round);

    /// <summary>Restarts the match (mp_restartgame 1).</summary>
    void RestartMatch();

    /// <summary>
    /// A yes/no vote by GameModeManager's rules (Votes in its config: style, percentage, duration, cooldown), started by caller.
    /// onPassed runs on the game thread if it passes. False when it can't start now (votes off, another vote, cooldown); the
    /// caller has been told why.
    /// </summary>
    bool StartVote(CCSPlayerController caller, string question, Action onPassed);
}

/// <summary>GameModeManager's warmup.</summary>
public interface IWarmupControl
{
    /// <summary>Schedules the warmup with this mode, found by its name (a warmup mode or a game mode). False when there's none.</summary>
    bool ScheduleWarmup(IMode mode);

    /// <summary>Ends the warmup if it's running.</summary>
    void EndWarmup();
}

/// <summary>The capability "game_mode:api": get it with <c>new PluginCapability&lt;IGameModeApi&gt;("game_mode:api").Get()</c>.</summary>
public interface IGameModeApi
{
    /// <summary>What GameModeManager knows now: modes, maps, settings and the game's state.</summary>
    IGameState State { get; }

    /// <summary>Changes the game: modes, maps, settings, actions and votes.</summary>
    IGameModeControl Control { get; }

    /// <summary>GameModeManager's warmup.</summary>
    IWarmupControl Warmup { get; }

    /// <summary>What GameModeManager tells other plugins.</summary>
    IGameModeEvents Events { get; }
}
