// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define interface
    /// <summary>
    /// An on/off setting: enable_&lt;name&gt;.cfg and disable_&lt;name&gt;.cfg in the settings folder. Turn it on or off with
    /// IGameModeControl.SetSetting. Two settings are equal when they have the same name and cfg files (any case).
    /// </summary>
    public interface ISetting
    {
        // Define interface properties
        /// <summary>The setting's name: its cfg files' name without enable_ or disable_, like "bots".</summary>
        public string Name { get; }

        /// <summary>Its enable cfg's file name in the settings folder, like "enable_bots.cfg". Empty when it has none.</summary>
        public string Enable { get; [Obsolete("Changes the cfg GameModeManager runs. To turn the setting on or off, use IGameModeControl.SetSetting. The setter is removed in 3.0.")] set; }

        /// <summary>Its disable cfg's file name in the settings folder, like "disable_bots.cfg". Empty when it has none.</summary>
        public string Disable { get; [Obsolete("Changes the cfg GameModeManager runs. To turn the setting on or off, use IGameModeControl.SetSetting. The setter is removed in 3.0.")] set; }

        /// <summary>The name players see: the "// name:" header in its cfg, else its name in title case.</summary>
        public string DisplayName { get; }

        // Define interface methods
        /// <summary>Empties the setting. It's GameModeManager's own setting, so this changes what GameModeManager uses.</summary>
        [Obsolete("Changes GameModeManager's own setting. Removed in 3.0.")]
        public void Clear();

        /// <summary>From the name (any case), so equal settings have the same hash.</summary>
        public int GetHashCode();

        /// <summary>True for a setting with the same name and cfg files (any case).</summary>
        public bool Equals(object? obj);
    }
}
