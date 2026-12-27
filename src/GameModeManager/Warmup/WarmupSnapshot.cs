// Included libraries
using System.Text;
using CounterStrikeSharp.API;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Cvars;

// Declare namespace
namespace GameModeManager.Warmup
{
    // Define class
    // What a warmup's cfg changes, so its end puts back exactly that, however it ends. The cfg and every cfg it execs are read
    // for the names they set, and the ConVars among them are saved just before it runs. Running server.cfg and the game's
    // gamemode cfg again instead missed what neither sets (mp_buytime 9999 stayed on a server.cfg without it, the warmup's
    // rifle on most) and redid what they set for the whole map.
    public sealed class WarmupSnapshot
    {
        // Define class properties
        private const int MaxDepth = 8; // cfgs that exec cfgs, this deep at most (and never one twice)
        private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _order = new();
        private string? _gameModeConfig;
        private bool _taken;
        private bool _unknown;

        // Define class methods
        // On the game thread, just before the warmup's cfg runs
        public void Take(string cfg)
        {
            Clear();
            _taken = true;

            CfgNames read = Read(cfg, ReadCfg);
            if (read.Missing.Contains(Normalize(cfg)))
            {
                // Not on disk where GameModeManager looks: nothing is known of what it sets
                _unknown = true;
                return;
            }

            // The game's own gamemode cfgs are in its VPK, not loose files: their names come from StockGameModeConVars, and the
            // current one runs again before the rest goes back, for any the game added since
            if (read.Missing.Any(IsGameModeConfig))
                _gameModeConfig = GameModeConfig();

            foreach (string name in read.Names)
            {
                if (_values.ContainsKey(name) || ConVar.Find(name) is not ConVar conVar)
                    continue;

                // A value with a quote can't be written back in one console command; no warmup ConVar has one
                string value = conVar.StringValue ?? "";
                if (value.Contains('"'))
                    continue;

                _values[name] = value;
                _order.Add(name);
            }
        }

        // On the game thread, when the warmup ends. Queued as commands, so it runs in order with the mode's cfg after it.
        public void Restore()
        {
            if (!_taken)
                return;

            if (_unknown)
            {
                // What a map load runs, as before. The warmup cfgs give a primary (dm, scoutz_only, awp_only) that a server.cfg
                // rarely resets, so the warmup's gun would carry into the mode: cleared first.
                Server.ExecuteCommand("mp_t_default_primary \"\"; mp_ct_default_primary \"\"");
                Server.ExecuteCommand("exec server.cfg");
                if (GameModeConfig() is string gameModeConfig)
                    Server.ExecuteCommand($"exec {gameModeConfig}");
            }
            else
            {
                if (_gameModeConfig != null)
                    Server.ExecuteCommand($"exec {_gameModeConfig}");
                foreach (string name in _order)
                    Server.ExecuteCommand($"{name} \"{_values[name]}\"");
            }

            Clear();
        }

        private void Clear()
        {
            _values.Clear();
            _order.Clear();
            _gameModeConfig = null;
            _taken = false;
            _unknown = false;
        }

        // The cfgs of these modes that aren't in the cfg folder, named "<mode> (<cfg>)": such a mode changes the map and nothing
        // else. The game's own gamemode cfgs are in its VPK, so they're never missing. Pure with readFile.
        internal static List<string> MissingConfigs(IEnumerable<IMode> modes, Func<string, string?> readFile) => modes
            .Where(mode => !IsGameModeConfig(Normalize(mode.Config)) && readFile(Normalize(mode.Config)) == null)
            .Select(mode => $"{mode.Name} ({mode.Config})").ToList();

        // A cfg from the server's cfg folder, or null
        internal static string? ReadCfg(string relative)
        {
            try
            {
                string path = Path.Combine(PluginState.GameController.ConfigDirectory, relative);
                return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string? GameModeConfig()
        {
            int gameType = ConVar.Find("game_type")?.GetPrimitiveValue<int>() ?? -1;
            int gameMode = ConVar.Find("game_mode")?.GetPrimitiveValue<int>() ?? -1;
            return GameModeConfig(gameType, gameMode);
        }

        internal static string? GameModeConfig(int gameType, int gameMode) => (gameType, gameMode) switch
        {
            (0, 0) => "gamemode_casual.cfg",
            (0, 1) => "gamemode_competitive.cfg",
            (0, 2) => "gamemode_competitive2v2.cfg",
            (1, 0) => "gamemode_armsrace.cfg",
            (1, 1) => "gamemode_demolition.cfg",
            (1, 2) => "gamemode_deathmatch.cfg",
            _ => null
        };

        // The game's gamemode cfgs (gamemode_deathmatch.cfg ...), which a warmup cfg can exec
        private static bool IsGameModeConfig(string cfg) => Path.GetFileName(cfg).StartsWith("gamemode_", StringComparison.OrdinalIgnoreCase);

        // Every ConVar Valve's stock gamemode cfgs set: gamemode_casual, _competitive, _competitive2v2, _deathmatch, _armsrace
        // and _demolition, the ones GameModeConfig runs. On a server they're inside the game's VPK (game/csgo/pak01_dir.vpk,
        // cfg folder), where they can't be read; the names are from SteamDatabase's copy of them (GameTracking-CS2,
        // game/csgo/cfg, as of 17 Nov 2026). An exec'd gamemode cfg that isn't a loose file counts as setting all of them.
        // More names than one cfg sets cost nothing: one the warmup didn't change goes back to the value it already has, and
        // one this game doesn't have is skipped. After a CS2 update that adds one, add it here.
        internal static readonly string[] StockGameModeConVars =
        {
            "ammo_grenade_limit_flashbang", "ammo_grenade_limit_total", "bot_autodifficulty_threshold_high", "bot_autodifficulty_threshold_low",
            "bot_chatter", "bot_defer_to_human_goals", "bot_defer_to_human_items", "bot_difficulty", "bot_quota",
            "bot_quota_mode", "cash_player_bomb_defused", "cash_player_bomb_planted", "cash_player_damage_hostage",
            "cash_player_interact_with_hostage", "cash_player_killed_enemy_default", "cash_player_killed_enemy_factor",
            "cash_player_killed_hostage", "cash_player_killed_teammate", "cash_player_rescued_hostage", "cash_team_bonus_shorthanded",
            "cash_team_elimination_bomb_map", "cash_team_elimination_hostage_map_ct", "cash_team_elimination_hostage_map_t",
            "cash_team_hostage_alive", "cash_team_hostage_interaction", "cash_team_loser_bonus", "cash_team_loser_bonus_consecutive_rounds",
            "cash_team_planted_bomb_but_defused", "cash_team_rescued_hostage", "cash_team_terrorist_win_bomb", "cash_team_win_by_defusing_bomb",
            "cash_team_win_by_hostage_rescue", "cash_team_win_by_time_running_out_bomb", "cash_team_win_by_time_running_out_hostage",
            "contributionscore_assist_reqs", "contributionscore_kill_reqs", "contributionscore_participation", "ff_damage_reduction_bullets",
            "ff_damage_reduction_grenade", "ff_damage_reduction_grenade_self", "ff_damage_reduction_other", "healthshot_health",
            "healthshot_healthboost_time", "mp_afterroundmoney", "mp_bot_ai_bt", "mp_buy_allow_grenades", "mp_buy_anywhere",
            "mp_buy_during_immunity", "mp_buytime", "mp_ct_default_melee", "mp_ct_default_primary", "mp_ct_default_secondary",
            "mp_death_drop_defuser", "mp_death_drop_grenade", "mp_death_drop_gun", "mp_default_team_winner_no_objective",
            "mp_defuser_allocation", "mp_display_kill_assists", "mp_endwarmup_player_count", "mp_force_pick_time",
            "mp_forcecamera", "mp_free_armor", "mp_freezetime", "mp_friendlyfire", "mp_halftime", "mp_limitteams",
            "mp_match_can_clinch", "mp_maxmoney", "mp_maxrounds", "mp_playercashawards", "mp_promoted_item_enabled",
            "mp_randomspawn", "mp_randomspawn_los", "mp_respawn_immunitytime", "mp_respawn_on_death_ct", "mp_respawn_on_death_t",
            "mp_round_restart_delay", "mp_roundtime", "mp_roundtime_defuse", "mp_roundtime_hostage", "mp_solid_teammates",
            "mp_starting_losses", "mp_startmoney", "mp_t_default_melee", "mp_t_default_primary", "mp_t_default_secondary",
            "mp_team_intro_type", "mp_teamcashawards", "mp_teammates_are_enemies", "mp_technical_timeout_duration_s",
            "mp_technical_timeout_per_team", "mp_timelimit", "mp_warmuptime", "mp_warmuptime_all_players_connected",
            "mp_weapons_allow_map_placed", "mp_weapons_allow_typecount", "mp_weapons_allow_zeus", "mp_weapons_glow_on_ground",
            "mp_win_panel_display_time", "r_decals_overide_fadestarttime_params", "spec_freeze_time", "spec_replay_enable",
            "sv_allow_annotations_access_level", "sv_allow_approximate_spawns", "sv_allow_votes", "sv_annotation_limits_max_rounds_per_half",
            "sv_auto_full_alltalk_during_warmup_half_end", "sv_deadtalk", "sv_disconnected_players_cleanup_delay",
            "sv_gameinstructor_enable", "sv_grenade_trajectory_time_spectator", "sv_health_approach_enabled", "sv_health_approach_speed",
            "sv_ignoregrenaderadio", "sv_infinite_ammo", "sv_max_deathmatch_respawns_per_tick", "sv_minimum_desired_chicken_count",
            "sv_sellback_enabled", "sv_spawn_random_nudge_offset", "sv_talk_enemy_dead", "sv_talk_enemy_living",
            "sv_vote_to_changelevel_before_match_point", "tv_delay"
        };

        // The names a cfg sets, and those of the cfgs it execs, in the order they run (each once). Commands are among them
        // (css_plugins, bot_kick): only ConVars are kept, when the snapshot is taken. Missing: the cfgs that couldn't be read;
        // a gamemode cfg among them still has its names, from StockGameModeConVars. RoundStart: the last command they give
        // exec_after_round_start (RoundStartHook), or null.
        public sealed record CfgNames(List<string> Names, List<string> Missing, string? RoundStart = null);

        public static CfgNames Read(string cfg, Func<string, string?> readFile)
        {
            var names = new List<string>();
            var missing = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? roundStart = null;
            ReadInto(Normalize(cfg), readFile, names, seen, missing, visited, ref roundStart, 0);
            return new CfgNames(names, missing, roundStart);
        }

        private static void ReadInto(string cfg, Func<string, string?> readFile, List<string> names, HashSet<string> seen, List<string> missing, HashSet<string> visited, ref string? roundStart, int depth)
        {
            if (depth > MaxDepth || !visited.Add(cfg))
                return;

            string? text = readFile(cfg);
            if (text == null)
            {
                missing.Add(cfg);
                // Not the warmup's own cfg: that missing means nothing is known (Take)
                if (depth > 0 && IsGameModeConfig(cfg))
                    names.AddRange(StockGameModeConVars.Where(seen.Add));
                return;
            }

            foreach (string line in text.Split('\n'))
            {
                foreach (List<string> command in Commands(line))
                {
                    string name = command[0];
                    if (name.Equals("exec", StringComparison.OrdinalIgnoreCase))
                    {
                        if (command.Count > 1)
                            ReadInto(Normalize(command[1]), readFile, names, seen, missing, visited, ref roundStart, depth + 1);
                        continue;
                    }

                    if (name.Equals(RoundStartHook.Command, StringComparison.OrdinalIgnoreCase) && command.Count > 1)
                        roundStart = string.Join(' ', command.Skip(1));

                    if (IsName(name) && seen.Add(name))
                        names.Add(name);
                }
            }
        }

        // One line's commands, split at ; and ended by //, as the console does: neither counts inside quotes
        internal static IEnumerable<List<string>> Commands(string line)
        {
            var command = new List<string>();
            var token = new StringBuilder();
            bool quoted = false;
            bool inToken = false;

            for (int i = 0; i <= line.Length; i++)
            {
                char c = i < line.Length ? line[i] : '\n';
                bool end = i == line.Length || (!quoted && (c == ';' || (c == '/' && i + 1 < line.Length && line[i + 1] == '/')));

                if (c == '"' && !end)
                {
                    quoted = !quoted;
                    inToken = true;
                    continue;
                }
                if (end || (!quoted && char.IsWhiteSpace(c)))
                {
                    if (inToken)
                        command.Add(token.ToString());
                    token.Clear();
                    inToken = false;

                    if (end)
                    {
                        if (command.Count > 0)
                            yield return command;
                        command = new List<string>();
                        if (c == '/' || i == line.Length)
                            yield break;
                    }
                    continue;
                }

                token.Append(c);
                inToken = true;
            }
        }

        private static bool IsName(string name)
        {
            return name.Length > 0 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.');
        }

        // As exec finds it: from the cfg folder, with .cfg added when it has no extension
        internal static string Normalize(string cfg)
        {
            string path = cfg.Trim().Replace('\\', '/').TrimStart('/');
            return Path.HasExtension(path) ? path : path + ".cfg";
        }
    }
}
