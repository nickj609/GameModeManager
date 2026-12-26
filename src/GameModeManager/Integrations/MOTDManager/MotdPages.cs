// Included libraries
using System.Text.Json;

// Declare namespace
namespace GameModeManager.Integrations.MOTDManager
{
    // Define class
    // MOTDManager's pages (the server's rules, a welcome message), for a row each in !game. It has no API, so the commands come
    // from its config file, with the same rules it uses itself (its Config.Validate). It can load after GameModeManager, or be
    // reloaded with other pages, so PlayerMenu asks each time !game opens.
    public static class MotdPages
    {
        // Define class properties
        public const string Name = "MOTDManager";
        private const int MaxLabel = 24; // Longer rows are cut off with "..."

        // Its own commands, which a page can't have
        private static readonly string[] Reserved = { "agree", "motd_mode", "motd_reload" };

        // Define class methods
        // The first command of each page, without the "!". None when MOTDManager isn't loaded
        public static List<string> Commands()
        {
            return LoadedPlugins.IsLoaded(Name) ? Parse(PluginDatabase.ReadConfig($"plugins/{Name}/{Name}.json")) : new();
        }

        // From its config, or none when it's missing or broken
        internal static List<string> Parse(JsonElement? config)
        {
            List<string> commands = new();
            if (config is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("Pages", out JsonElement pages) || pages.ValueKind != JsonValueKind.Array)
                return commands;

            HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> taken = new(Reserved);
            foreach (JsonElement page in pages.EnumerateArray())
            {
                if (page.ValueKind != JsonValueKind.Object || !page.TryGetProperty("File", out JsonElement name) || name.ValueKind != JsonValueKind.String)
                    continue;

                // It leaves out a page without a .md file of its own
                string file = name.GetString()!.Trim();
                if (file != Path.GetFileName(file) || !file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || !files.Add(file))
                    continue;

                if (!page.TryGetProperty("Commands", out JsonElement typed) || typed.ValueKind != JsonValueKind.Array)
                    continue;

                // Every command is taken for the pages after it, the first one is the row's
                List<string> own = typed.EnumerateArray().Where(command => command.ValueKind == JsonValueKind.String)
                    .Select(command => Normalize(command.GetString()!)).Where(command => command.Length > 0 && taken.Add(command)).ToList();
                if (own.Count > 0)
                    commands.Add(own[0]);
            }
            return commands;
        }

        // "!Rules", "/rules" and "css_rules" are "rules". Empty when it can't be a command
        internal static string Normalize(string typed)
        {
            string command = typed.Trim().TrimStart('!', '/').ToLowerInvariant();
            if (command.StartsWith("css_", StringComparison.Ordinal))
                command = command[4..];
            return command.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? command : "";
        }

        // A row's text, for a page whose command isn't "rules" (that one is translated): "server_info" is "Server info"
        public static string Label(string command)
        {
            if (command == "motd")
                return "MOTD";

            string label = command.Replace('_', ' ').Trim();
            if (label.Length == 0)
                return command;
            label = char.ToUpperInvariant(label[0]) + label[1..];
            return label.Length > MaxLabel ? label[..MaxLabel].TrimEnd() : label;
        }
    }
}
