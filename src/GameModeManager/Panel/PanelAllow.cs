// Declare namespace
namespace GameModeManager.Panel
{
    // Define class
    // Panel.Allow: the groups of commands this server takes from the panel. The panel checks each admin's flags before it sends
    // a command; this is the server owner's own limit on top, so a panel that has a bug or was broken into can't do more here
    // than the owner allows (unload plugins, add admins, run the console). It's no limit for a leaked server token: that only
    // lets someone pose as this server (SECURITY.md). "all", the default, takes every command, as before.
    // The status and whois (the panel's roles) always go.
    public sealed class PanelAllow
    {
        // Define class properties
        public const string All = "all";

        // Each group and its commands. Changing the game, by the panel's pages; the plugins' lists, skins and store last
        public static readonly IReadOnlyDictionary<string, string[]> Groups = new Dictionary<string, string[]>
        {
            ["maps"] = new[] { "change_mode", "set_next_mode", "random_mode", "change_map", "set_next_map", "random_map", "start_vote" },
            ["settings"] = new[] { "set_setting", "set_value" },
            ["actions"] = new[] { "run_action" },
            ["warmup"] = new[] { "start_warmup", "schedule_warmup", "end_warmup" },
            ["rounds"] = new[] { "pause", "cancel_pause", "unpause", "timeout", "replay_round", "replay_last", "restore_round", "freeze", "end_round", "restart_match" },
            ["rotation"] = new[] { "set_rotation" },
            ["matchzy"] = new[] { "matchzy" },
            ["server"] = new[] { "set_hostname", "set_teamname" },
            ["plugins"] = new[] { "plugin" },
            ["moderation"] = new[] { "moderate" },
            ["console"] = new[] { "console" },
            ["lists"] = new[] { "query" },
            ["skins"] = new[] { "skins", "skin_set" },
            ["store"] = new[] { "store", "store_do" }
        };

        private static readonly Dictionary<string, string> GroupOfCommand =
            Groups.SelectMany(group => group.Value.Select(command => (command, group.Key))).ToDictionary(pair => pair.command, pair => pair.Key);

        public static readonly PanelAllow Everything = new(null);

        private readonly HashSet<string>? _groups;   // Null: all

        // Define class constructor
        private PanelAllow(HashSet<string>? groups)
        {
            _groups = groups;
        }

        // Define class methods
        // From the config: "all", or group names in any case (a comma inside one entry splits it too). Names that aren't a
        // group are left out and returned, for one warning in the log. An empty list allows only reading.
        public static PanelAllow From(IEnumerable<string?>? allow, out List<string> unknown)
        {
            unknown = new();
            if (allow == null)
                return Everything;
            var groups = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in allow.SelectMany(entry => (entry ?? "").Split(',')).Select(name => name.Trim().ToLowerInvariant()).Where(name => name.Length > 0))
            {
                if (name == All)
                    return Everything;
                if (Groups.ContainsKey(name))
                    groups.Add(name);
                else
                    unknown.Add(name);
            }
            return new PanelAllow(groups);
        }

        // The group a command is in, or null for one in none (whois, or a name this version doesn't know)
        public static string? GroupOf(string command) => GroupOfCommand.GetValueOrDefault(command);

        public bool AllowsEverything => _groups == null;

        // In the order of Groups
        public IEnumerable<string> AllowedGroups => _groups == null ? Groups.Keys : Groups.Keys.Where(_groups.Contains);

        // For the hello (PanelHello): ["all"], or the groups it takes, none for read only
        public List<string> ForHello() => _groups == null ? new() { All } : AllowedGroups.ToList();

        // whois only reads the signed-in person's flags, and the panel needs it for everyone's roles. Any other command in no
        // group is refused while the list is limited, so one added later can't get past it
        public bool Allows(string command) => _groups == null || command == "whois" || (GroupOf(command) is string group && _groups.Contains(group));
    }
}
