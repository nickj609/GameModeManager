// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define enum
    /// <summary>
    /// Whether a setting is on now, read from the server: its enable and disable cfg files compared with the ConVars and plugins
    /// they change.
    /// </summary>
    public enum SettingState
    {
        /// <summary>Nothing in its cfg files can be checked (only commands like say or echo).</summary>
        Unknown,

        /// <summary>The server matches its enable cfg more closely than its disable cfg.</summary>
        On,

        /// <summary>It matches its disable cfg more closely, or, without a disable cfg, its enable cfg isn't fully in effect.</summary>
        Off,

        /// <summary>It matches both equally (menus show it as off).</summary>
        Mixed
    }
}
