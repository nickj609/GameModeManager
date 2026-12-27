// Declare namespace
namespace GameModeManager.Modes
{
    // Define class
    // What a mode's cfgs leave behind: the game rules they set (the web panel lists them on the mode's page) and the plugins they
    // load (!game's Mode Commands), read from the files without running them. ModeCfgs reads every mode's.
    public sealed record ModeCfg(Dictionary<string, string> Rules, List<string> Plugins)
    {
        // Define class properties
        // The ConVars the panel turns into rules, in the order it's sent them. It knows only these: add one there too
        public static readonly string[] RuleConVars =
        {
            "mp_maxrounds", "mp_match_can_clinch", "mp_overtime_enable", "mp_roundtime", "mp_roundtime_defuse", "mp_roundtime_hostage",
            "mp_timelimit", "mp_ignore_round_win_conditions", "mp_friendlyfire", "ff_damage_reduction_bullets", "mp_teammates_are_enemies",
            "mp_solid_teammates", "mp_respawn_on_death_ct", "mp_respawn_on_death_t", "mp_randomspawn", "mp_buytime", "mp_buy_anywhere",
            "mp_startmoney", "mp_free_armor", "mp_ct_default_primary", "mp_t_default_primary", "mp_ct_default_secondary",
            "mp_t_default_secondary", "mp_weapons_allow_map_placed", "sv_infinite_ammo", "mp_damage_headshot_only", "sv_gravity",
            "sv_airaccelerate", "sv_autobunnyhopping", "sv_falldamage_scale", "sv_full_alltalk"
        };

        private const string GameType = "game_type";
        private const string GameMode = "game_mode";
        private const string MatchZyStart = "matchzy_autostart_mode";

        // Define class methods
        // Every cfg a map in this mode runs, in the order the server does, so the last value is the one that stays. The mode's cfg
        // comes first: ServerManager runs it before it changes the map. The map load then runs server.cfg and the game's own cfg
        // for the mode's game type over it. After those come what was left for the map start, and the mode's settings cfg
        // (ModeManager runs that at each map start). Null when the mode's cfg isn't there. Pure: no server calls, and off the game
        // thread is fine.
        internal static ModeCfg? Read(string config, Func<string, string?> readFile)
        {
            var console = new CfgConsole(readFile);
            if (!console.Exec(config))
                return null;

            console.OfMode = false; // What server.cfg loads isn't this mode's
            string? gameCfg = GameCfg(console); // Before server.cfg: the map loads with the mode's game type
            console.Exec("server.cfg");
            if (gameCfg != null)
            {
                console.Exec(gameCfg);
                console.Exec(gameCfg.Replace(".cfg", "_server.cfg")); // The game runs the owner's own after it, when there is one
            }

            console.OfMode = true;
            console.RunLater();
            console.Run(RoundStartHook.SettingsConfig(config));

            // MatchZy runs its own cfg over the mode's when its match or practice starts
            if (console.Plugins.Contains(LoadedPlugins.MatchZy, StringComparer.OrdinalIgnoreCase) && MatchZyCfg(console, readFile) is string matchZyCfg)
                console.Run(matchZyCfg);
            console.RunRoundStart();

            var rules = new Dictionary<string, string>();
            foreach (string name in RuleConVars)
                if (console.Value(name) is string value)
                    rules[name] = value;
            return new ModeCfg(rules, console.Plugins);
        }

        private static string? GameCfg(CfgConsole console)
        {
            if (!int.TryParse(console.Value(GameType), out int gameType) || !int.TryParse(console.Value(GameMode), out int gameMode))
                return null;
            return (gameType, gameMode) == (0, 6) ? "gamemode_rush.cfg" : WarmupSnapshot.GameModeConfig(gameType, gameMode);
        }

        // matchzy_autostart_mode: 0 neither, 1 a match (live.cfg runs live_override.cfg itself, the same for wingman), 2 practice.
        // MatchZy's config.cfg has the value for a mode that doesn't set it, and without that it's a match.
        private static string? MatchZyCfg(CfgConsole console, Func<string, string?> readFile)
        {
            string? start = console.Value(MatchZyStart);
            if (start == null)
            {
                var own = new CfgConsole(readFile);
                own.Run("MatchZy/config.cfg");
                start = own.Value(MatchZyStart) ?? "1";
            }
            return start switch
            {
                "1" => console.Value(GameMode) == "2" ? "MatchZy/live_wingman.cfg" : "MatchZy/live.cfg",
                "2" => "MatchZy/prac.cfg",
                _ => null
            };
        }

        // Define class
        // Just enough of the game's console to follow cfgs: exec, ConVars, css_plugins, and CS2_ExecAfter's commands that run
        // others later. It keeps only the ConVars asked about, so a password in a cfg isn't held.
        private sealed class CfgConsole
        {
            // Define class properties
            private const int MaxDepth = 8; // cfgs that exec cfgs, this deep at most
            private static readonly HashSet<string> Kept = new(RuleConVars, StringComparer.OrdinalIgnoreCase) { GameType, GameMode, MatchZyStart };
            private readonly Func<string, string?> _readFile;
            private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _running = new(StringComparer.OrdinalIgnoreCase); // One inside itself is skipped; again later, it runs again
            private readonly List<(List<string> Command, bool OfMode)> _later = new();
            private (List<string> Command, bool OfMode)? _roundStart;

            public bool OfMode { get; set; } = true; // The cfg running is the mode's, not one every mode's maps run
            public List<string> Plugins { get; } = new(); // The mode's, by file name, as css_plugins load names them

            // Define class constructor
            public CfgConsole(Func<string, string?> readFile) => _readFile = readFile;

            // Define class methods
            public string? Value(string name) => _values.GetValueOrDefault(name);

            // A cfg, then what it left for later
            public void Run(string cfg)
            {
                Exec(cfg);
                RunLater();
            }

            // What the cfgs left for later (exec_after_map_start, exec_after_delay). Each once: a cfg can put itself off again
            public void RunLater()
            {
                bool ofMode = OfMode;
                var ran = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _later.Count; i++)
                {
                    if (!ran.Add(string.Join(' ', _later[i].Command)))
                        continue;
                    OfMode = _later[i].OfMode;
                    Do(_later[i].Command);
                }
                _later.Clear();
                OfMode = ofMode;
            }

            // exec_after_round_start keeps one command, the last given, and runs it at every round start: after everything else
            public void RunRoundStart()
            {
                if (_roundStart != null)
                    Do(_roundStart.Value.Command);
            }

            // A cfg and those it execs, now. False when it isn't there
            public bool Exec(string cfg)
            {
                string path = WarmupSnapshot.Normalize(cfg);
                if (_running.Count >= MaxDepth || !_running.Add(path))
                    return false;

                string? text = _readFile(path) ?? GameModeCfgs.Text(path);
                foreach (string line in (text ?? "").Split('\n'))
                    foreach (List<string> command in WarmupSnapshot.Commands(line))
                        Do(command);
                _running.Remove(path);
                return text != null;
            }

            private void Do(List<string> command)
            {
                // One quoted command, like exec_after_map_start "exec casual_settings.cfg", is a line of its own
                if (command.Count == 1 && command[0].Any(char.IsWhiteSpace))
                {
                    foreach (List<string> inner in WarmupSnapshot.Commands(command[0]))
                        if (inner.Count > 1)
                            Do(inner);
                    return;
                }
                if (command.Count < 2)
                    return;

                switch (command[0].ToLowerInvariant())
                {
                    case "exec" or "execifexists":
                        Exec(command[1]);
                        break;
                    case "exec_after_map_start":
                        _later.Add((command.Skip(1).ToList(), OfMode));
                        break;
                    case "exec_after_delay":
                        _later.Add((command.Skip(2).ToList(), OfMode));
                        break;
                    case RoundStartHook.Command when OfMode || _roundStart is not { OfMode: true }: // RoundStartHook puts the mode's own back
                        _roundStart = (command.Skip(1).ToList(), OfMode);
                        break;
                    case "css_plugins" when command.Count > 2:
                        SetPlugin(command[1].ToLowerInvariant(), LoadedPlugins.NameIn(command[2]));
                        break;
                    case string name when Kept.Contains(name):
                        _values[name] = command[1].Trim().ToLowerInvariant() switch { "true" => "1", "false" => "0", _ => command[1].Trim() };
                        break;
                }
            }

            // As CounterStrikeSharp does: reload and restart leave a loaded plugin loaded, and don't load one that isn't
            private void SetPlugin(string action, string plugin)
            {
                if (action is "unload" or "stop")
                    Plugins.RemoveAll(name => name.Equals(plugin, StringComparison.OrdinalIgnoreCase));
                else if (action is "load" or "start" && OfMode && !Plugins.Contains(plugin, StringComparer.OrdinalIgnoreCase))
                    Plugins.Add(plugin);
            }
        }
    }
}
