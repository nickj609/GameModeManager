// Included libraries
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Configuration
{
    // Define class
    // CounterStrikeSharp only writes GameModeManager.json the first time, so settings added in later versions never show up in
    // an older file. On load, this adds every missing setting with its default, section by section (lists like GameModes.List
    // are left alone), and sets Version to the current one. Values already in the file are never changed. The file before the
    // change is kept next to it as GameModeManager.json.v<old version>.bak, with its comments: the rewritten file has none.
    public static class ConfigUpgrade
    {
        // Define class properties
        private static readonly JsonSerializerOptions WriteOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Mode names and paths stay readable
        };

        private static readonly JsonDocumentOptions ReadOptions = new()
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        // Define class methods
        public static void Run(string moduleName, Config config, ILogger logger)
        {
            try
            {
                // The same folder CounterStrikeSharp reads it from: addons/counterstrikesharp/configs/plugins/<name>
                string root = new FileInfo(typeof(BasePlugin).Assembly.Location).Directory!.Parent!.FullName;
                string folder = Path.Combine(root, "configs", "plugins", moduleName);
                string path = Path.Combine(folder, moduleName + ".json");
                if (!File.Exists(path) || File.Exists(Path.Combine(folder, moduleName + ".toml")))
                    return;

                if (JsonNode.Parse(File.ReadAllText(path), documentOptions: ReadOptions) is not JsonObject file)
                    return;
                if (JsonSerializer.SerializeToNode(config, WriteOptions) is not JsonObject current)
                    return;

                List<string> unknown = Unknown(file, current);
                if (unknown.Count > 0)
                    logger.LogWarning("GameModeManager.json has settings that don't exist, so they do nothing: {List}. Check their spelling and capitals, or take them out.", string.Join(", ", unknown));

                List<string> added = new();
                Merge(file, current, "", added);

                int oldVersion = config.Version;
                int newVersion = new Config().Version;
                bool versionChanged = oldVersion < newVersion;
                if (added.Count == 0 && !versionChanged)
                    return;

                file["Version"] = Math.Max(oldVersion, newVersion);
                config.Version = Math.Max(oldVersion, newVersion);

                string backup = Backup(path, oldVersion);

                // Written next to it, then moved over it, so a crash or a full disk mid-write never leaves a half-written config
                string header = $"// Updated by GameModeManager to config version {config.Version}: missing settings were added with their defaults. The previous file is {Path.GetFileName(backup)}.\n";
                File.WriteAllText(path + ".tmp", header + file.ToJsonString(WriteOptions));
                File.Move(path + ".tmp", path, overwrite: true);

                logger.LogInformation("GameModeManager.json updated from config version {Old} to {New}: added {Count} setting(s) with their defaults{List}. The previous file is {Backup}.",
                    oldVersion, config.Version, added.Count, added.Count > 0 ? $" ({string.Join(", ", added)})" : "", Path.GetFileName(backup));
            }
            catch (Exception error)
            {
                // The plugin works the same without it: the missing settings use their defaults
                logger.LogWarning("Couldn't add new settings to GameModeManager.json: {Error}", error.Message);
            }
        }

        // Keeps the file as it is beside it, and returns the copy's path. An earlier copy of that version with other values in
        // it stays, and this one is numbered: .v19.bak, .v19.2.bak
        internal static string Backup(string path, int version)
        {
            string backup = $"{path}.v{version}.bak";
            for (int number = 2; File.Exists(backup) && !File.ReadAllBytes(backup).AsSpan().SequenceEqual(File.ReadAllBytes(path)); number++)
                backup = $"{path}.v{version}.{number}.bak";
            if (!File.Exists(backup))
                File.Copy(path, backup);
            return backup;
        }

        // The names in the file that no setting has, with the one that was probably meant: a misspelled name, or one in the wrong
        // case, is ignored, and its setting stays at its default. In lists too: current is the config read from this file, so an
        // entry is at the same place in both.
        public static List<string> Unknown(JsonNode? file, JsonNode? current, string prefix = "")
        {
            var unknown = new List<string>();
            if (file is JsonArray fileList && current is JsonArray currentList)
            {
                for (int i = 0; i < fileList.Count && i < currentList.Count; i++)
                    unknown.AddRange(Unknown(fileList[i], currentList[i], $"{prefix.TrimEnd('.')}[{i}]."));
                return unknown;
            }
            if (file is not JsonObject fileSection || current is not JsonObject currentSection)
                return unknown;

            foreach (var (key, value) in fileSection)
            {
                if (currentSection.TryGetPropertyValue(key, out JsonNode? known))
                    unknown.AddRange(Unknown(value, known, prefix + key + "."));
                // "$schema" is for editors, and CounterStrikeSharp writes ConfigVersion in some plugins' files
                else if (!key.StartsWith('$') && key != "ConfigVersion")
                    unknown.Add(prefix + key + (Closest(key, currentSection.Select(setting => setting.Key).Where(name => !fileSection.ContainsKey(name))) is string meant ? $" ({meant}?)" : ""));
            }
            return unknown;
        }

        // The name that's at most a third of its letters away, in any case. Null when none is that near.
        private static string? Closest(string name, IEnumerable<string> names)
        {
            var nearest = names.Select(other => (Name: other, Distance: Distance(name.ToLowerInvariant(), other.ToLowerInvariant())))
                .OrderBy(other => other.Distance).FirstOrDefault();
            return nearest.Name != null && nearest.Distance <= name.Length / 3 ? nearest.Name : null;
        }

        // How many letters to add, take out or replace to turn one into the other
        private static int Distance(string a, string b)
        {
            int[] row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int above = row[j];
                    row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = above;
                }
            }
            return row[b.Length];
        }

        // Adds what the file doesn't have, section by section. Returns the names it added, like "Votes.NativeQuestions".
        private static void Merge(JsonObject file, JsonObject current, string prefix, List<string> added)
        {
            foreach (var (key, value) in current)
            {
                if (!file.TryGetPropertyValue(key, out JsonNode? existing))
                {
                    file[key] = value?.DeepClone();
                    added.Add(prefix + key);
                }
                else if (existing is JsonObject fileSection && value is JsonObject currentSection)
                    Merge(fileSection, currentSection, prefix + key + ".", added);
            }
        }
    }
}
