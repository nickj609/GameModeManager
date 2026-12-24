// Included libraries
using System.Text.Json;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager
{
    // Define class
    // What GameModeManager knows of the game that the server doesn't: the mode (a map can be in several), the modes played
    // before it, how far mode rotation has got, and what the mode's cfg set for RTV and the warmup. Saved when the plugin
    // unloads, and read when it loads on the same map (css_plugins reload or load, or a new DLL copied in): CounterStrikeSharp
    // fires no map start then, and the config's defaults would say Casual on a Surf map. Used once, then deleted.
    public sealed class ReloadState
    {
        // Define class properties
        private static readonly TimeSpan MaxAge = TimeSpan.FromHours(1); // Older, and the server has likely moved on since
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        public string Map { get; set; } = "";
        public DateTime SavedUtc { get; set; }
        public string Mode { get; set; } = "";
        public List<string> RecentModes { get; set; } = new();
        public int MapRotations { get; set; }
        public bool RtvInMode { get; set; } = true;
        public bool WarmupScheduled { get; set; }
        public string WarmupMode { get; set; } = "";

        // Define class methods
        // Saved on this map, not long ago
        public bool AppliesTo(string map, DateTime nowUtc)
        {
            return Map.Length > 0 && Map.Equals(map, StringComparison.OrdinalIgnoreCase)
                && nowUtc - SavedUtc < MaxAge && SavedUtc <= nowUtc.AddMinutes(1);
        }

        // The saved mode, if this server still has it
        public IMode? FindMode(IReadOnlyDictionary<string, IMode> modes)
        {
            return modes.TryGetValue(Mode, out IMode? mode) ? mode : null;
        }

        public void Save(string path, ILogger logger)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Options));
                File.Move(path + ".tmp", path, overwrite: true);
            }
            catch (Exception error)
            {
                logger.LogWarning("Couldn't save the mode for the next load ({File}): {Error}", path, error.Message);
            }
        }

        public static ReloadState? Read(string path, ILogger logger)
        {
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<ReloadState>(File.ReadAllText(path)) : null;
            }
            catch (Exception error)
            {
                logger.LogWarning("Couldn't read the mode saved by the last load ({File}): {Error}", path, error.Message);
                return null;
            }
        }

        public static void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
            }
        }
    }
}
