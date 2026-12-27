// Included libraries
using System.Text.Json;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager
{
    // Define class
    // What GameModeManager knows of the game that the server doesn't: the mode (a map can be in several), the modes played
    // before it, how far mode rotation has got, what the mode's cfg set for RTV, the warmup and store agents' legs, whether map
    // rotation is on, and the time limit counting down. Saved when the plugin unloads, and read when it loads on the same map
    // (css_plugins reload or load, or a new DLL copied in): CounterStrikeSharp fires no map start then, and the config's defaults
    // would say Casual on a Surf map. Used once, then deleted.
    public sealed class ReloadState
    {
        // Define class properties
        private static readonly TimeSpan MaxAge = TimeSpan.FromHours(1); // Older, and the server has likely moved on since
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        public string Map { get; set; } = "";
        public DateTime SavedUtc { get; set; }
        public DateTime MapStartedUtc { get; set; }   // Round backups from before it are another map's
        public string Mode { get; set; } = "";
        public List<string> RecentModes { get; set; } = new();
        public int MapRotations { get; set; }
        public bool RtvInMode { get; set; } = true;
        public bool WarmupScheduled { get; set; }
        public string WarmupMode { get; set; } = "";

        // What an admin, the panel or a mode's cfg set this map, each with the config's value then: a reload that brings a
        // changed config (the usual way to apply one) takes the new config's value instead. Null in a file without them.
        public Kept<bool>? RotationsEnabled { get; set; }
        public Kept<int>? WarmupMinPlayers { get; set; }
        public Kept<bool>? WarmupReady { get; set; }
        public Kept<int>? WarmupReadyPercent { get; set; }

        // What the mode's cfg set for map votes (css_mapvote_auto, css_mapvote_extend), null when it didn't
        public bool? MapVoteAuto { get; set; }
        public bool? MapVoteExtend { get; set; }

        // The mode's cfg hides store agents' legs (css_store_hidelegs). The unload gives the store its own values back
        public bool StoreLegsHidden { get; set; }

        // The time limit counting down, and what it wrote over mp_timelimit; null when there's none
        public TimeLimitSave? TimeLimit { get; set; }

        // Define nested classes
        // A value saved with the config's value at the time
        public sealed record Kept<T>(T Value, T Config) where T : struct
        {
            // The saved value, unless the config's has changed since
            public T For(T config) => EqualityComparer<T>.Default.Equals(Config, config) ? Value : config;
        }

        // TimeLimitManager's state. Times are the map's clock (Server.CurrentTime), which a reload on the same map doesn't reset.
        public sealed class TimeLimitSave
        {
            public bool Enabled { get; set; }            // Counting down: from !timelimit or css_timelimit
            public bool Custom { get; set; }             // With seconds; else mp_timelimit's time left
            public float Duration { get; set; }          // The custom limit's seconds, from StartTime
            public float StartTime { get; set; }
            public float Offset { get; set; }            // Seconds of the match played when it started
            public float? SavedTimeLimit { get; set; }   // mp_timelimit before the custom limit, put back when it ends
            public float WrittenTimeLimit { get; set; }  // What the custom limit wrote there

            // The custom limit's seconds left at now; 0 when it's up, or when the clock is behind its start (another map since)
            public float SecondsLeft(float now) => now < StartTime ? 0f : Math.Max(0f, Duration - (now - StartTime));
        }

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
