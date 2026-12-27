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
        private static string? _set; // The command a cfg that ran set, null for none

        // Define class methods
        // A cfg is about to run
        public static void Ran(string cfg)
        {
            if (In(cfg) is string command)
                _set = command;
        }

        // A setting's cfg is about to run. A command that sets the same ConVars again at each round start would undo it (Kus's
        // modes with all-talk run alltalk_on.cfg that way, so Alltalk turned off came back on), so it ends here. What it set
        // stays as it is, and the mode's cfg gives it again at its next map.
        public static void Changed(string cfg)
        {
            bool undone = Undoes(_set, cfg, WarmupSnapshot.ReadCfg);
            Ran(cfg); // One with a command of its own replaces it
            if (!undone)
                return;
            _set = Nothing;
            Server.ExecuteCommand($"{Command} \"{Nothing}\"");
        }

        // Whether a command run at each round start sets a ConVar that this cfg sets too. Pure: no server calls.
        internal static bool Undoes(string? command, string cfg, Func<string, string?> readFile)
        {
            if (command == null || command == Nothing)
                return false;
            var changed = WarmupSnapshot.Read(cfg, readFile);
            if (changed.RoundStart != null)
                return false;
            // The command is read as a cfg of one line: it can exec others, or set ConVars itself
            const string line = "(round start).cfg";
            return WarmupSnapshot.Read(line, file => file == line ? command : readFile(file)).Names
                .Intersect(changed.Names, StringComparer.OrdinalIgnoreCase).Any(name => !name.Equals("echo", StringComparison.OrdinalIgnoreCase));
        }

        // After a mode's cfgs have run. Nothing is sent on a server whose cfgs don't use the command.
        public static void Reset(IMode mode)
        {
            string? own = Own(mode);
            string? command = Next(own, _set != null);
            _set = own;
            if (command != null)
                Server.ExecuteCommand($"{Command} \"{command}\"");
        }

        // Loaded mid-map: the mode's cfgs ran under the last load, and what they set is still there for the next mode to end
        public static void Resume(IMode mode) => _set = Own(mode);

        private static string? Own(IMode mode) => In(SettingsConfig(mode)) ?? In(mode.Config);

        // The command to set now: the mode's own, nothing in place of a leftover, or null to leave it alone. One with a quote
        // in it can't be written in one console command: the cfg that has it set it itself.
        public static string? Next(string? own, bool left) => own == null ? left ? Nothing : null : own.Contains('"') ? null : own;

        // <mode>_settings.cfg, which runs at each map start
        public static string SettingsConfig(IMode mode) => SettingsConfig(mode.Config);
        internal static string SettingsConfig(string config) => $"{PluginExtensions.RemoveCfgExtension(config)}_settings.cfg";

        private static string? In(string cfg) => WarmupSnapshot.Read(cfg, WarmupSnapshot.ReadCfg).RoundStart;
    }
}
