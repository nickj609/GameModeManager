// Included libraries
using CounterStrikeSharp.API;
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Modes
{
    // Define class
    // CS2_ExecAfter's exec_after_round_start keeps one command and runs it at every round start until another replaces it: map
    // and mode changes don't. So a warmup or mode whose cfg turns all-talk on that way left it on in every later match. This
    // puts the current mode's own command back, or one that does nothing.
    public static class RoundStartHook
    {
        // Define class properties
        public const string Command = "exec_after_round_start";
        private const string Nothing = "echo";
        private static bool _set; // A cfg that ran set one

        // Define class methods
        // A cfg is about to run
        public static void Ran(string cfg)
        {
            if (In(cfg) != null)
                _set = true;
        }

        // After a mode's cfgs have run. Nothing is sent on a server whose cfgs don't use the command.
        public static void Reset(IMode mode)
        {
            string? own = Own(mode);
            string? command = Next(own, _set);
            _set = own != null;
            if (command != null)
                Server.ExecuteCommand($"{Command} \"{command}\"");
        }

        // Loaded mid-map: the mode's cfgs ran under the last load, and what they set is still there for the next mode to end
        public static void Resume(IMode mode) => _set = Own(mode) != null;

        private static string? Own(IMode mode) => In(SettingsConfig(mode)) ?? In(mode.Config);

        // The command to set now: the mode's own, nothing in place of a leftover, or null to leave it alone. One with a quote
        // in it can't be written in one console command: the cfg that has it set it itself.
        public static string? Next(string? own, bool left) => own == null ? left ? Nothing : null : own.Contains('"') ? null : own;

        // <mode>_settings.cfg, which runs at each map start
        public static string SettingsConfig(IMode mode) => $"{PluginExtensions.RemoveCfgExtension(mode.Config)}_settings.cfg";

        private static string? In(string cfg) => WarmupSnapshot.Read(cfg, WarmupSnapshot.ReadCfg).RoundStart;
    }
}
