// Included libraries
using System.Text;
using CounterStrikeSharp.API;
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

            // The game's own gamemode cfgs may not be loose files: run the current one again before the rest goes back
            if (read.Missing.Any(file => Path.GetFileName(file).StartsWith("gamemode_", StringComparison.OrdinalIgnoreCase)))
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

        private static string? ReadCfg(string relative)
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

            return (gameType, gameMode) switch
            {
                (0, 0) => "gamemode_casual.cfg",
                (0, 1) => "gamemode_competitive.cfg",
                (0, 2) => "gamemode_competitive2v2.cfg",
                (1, 0) => "gamemode_armsrace.cfg",
                (1, 1) => "gamemode_demolition.cfg",
                (1, 2) => "gamemode_deathmatch.cfg",
                _ => null
            };
        }

        // The names a cfg sets, and those of the cfgs it execs, in the order they run (each once). Commands are among them
        // (css_plugins, bot_kick): only ConVars are kept, when the snapshot is taken. Missing: the cfgs that couldn't be read.
        public sealed record CfgNames(List<string> Names, List<string> Missing);

        public static CfgNames Read(string cfg, Func<string, string?> readFile)
        {
            var names = new List<string>();
            var missing = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadInto(Normalize(cfg), readFile, names, seen, missing, visited, 0);
            return new CfgNames(names, missing);
        }

        private static void ReadInto(string cfg, Func<string, string?> readFile, List<string> names, HashSet<string> seen, List<string> missing, HashSet<string> visited, int depth)
        {
            if (depth > MaxDepth || !visited.Add(cfg))
                return;

            string? text = readFile(cfg);
            if (text == null)
            {
                missing.Add(cfg);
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
                            ReadInto(Normalize(command[1]), readFile, names, seen, missing, visited, depth + 1);
                        continue;
                    }

                    if (IsName(name) && seen.Add(name))
                        names.Add(name);
                }
            }
        }

        // One line's commands, split at ; and ended by //, as the console does: neither counts inside quotes
        private static IEnumerable<List<string>> Commands(string line)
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
        private static string Normalize(string cfg)
        {
            string path = cfg.Trim().Replace('\\', '/').TrimStart('/');
            return Path.HasExtension(path) ? path : path + ".cfg";
        }
    }
}
