// Included libraries
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Shared;

// Define interface
/// <summary>
/// What GameModeManager tells other plugins. Every event runs on the game thread. A handler that throws is logged and skipped,
/// so it can't stop GameModeManager or the other handlers.
/// </summary>
public interface IGameModeEvents
{
    /// <summary>The mode changed: the old one, then the new one. Raised when the new mode's cfg runs (css_gamemode).</summary>
    event Action<IMode, IMode>? ModeChanged;

    /// <summary>GameModeManager is about to change the map: the map's name, or its workshop ID.</summary>
    event Action<string>? MapChanging;

    /// <summary>The next map or mode was set (by an admin, a vote, or GameModeManager): its name as players see it.</summary>
    event Action<string>? NextMapSet;

    /// <summary>A setting was turned on (true) or off (false) by GameModeManager: a menu, a command, a vote or this API.</summary>
    event Action<ISetting, bool>? SettingChanged;

    /// <summary>A value setting was set: the setting, then the value's label.</summary>
    event Action<IValueSetting, string>? ValueSettingChanged;

    /// <summary>An action ran.</summary>
    event Action<IGameAction>? ActionRun;

    /// <summary>A yes/no vote ended: its title, whether it passed, then the yes and no counts.</summary>
    event Action<string, bool, int, int>? VoteFinished;

    /// <summary>The match went back to the start of this round (1 = the first round).</summary>
    event Action<int>? RoundRestored;

    /// <summary>GameModeManager's warmup started: its warmup mode.</summary>
    event Action<IMode>? WarmupStarted;

    /// <summary>GameModeManager's warmup ended.</summary>
    event Action? WarmupEnded;
}
