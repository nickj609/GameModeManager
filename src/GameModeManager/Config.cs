// Included libraries
using System.Collections;
using System.Reflection;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager
{
    // Define class dependencies
    public class ScheduleEntry
    {
        public string Time { get; set; } = "10:00"; // Time of the rotation (e.g., "10:00")
        public string Mode { get; set; } = "Casual"; // Optional: Game mode to rotate to (if specified)
    }

    public class ModeEntry
    {
        public string Name { get; set; } = "Casual";
        public string Config { get; set; } = "casual.cfg";
        public string? DefaultMap { get; set; } = null;
        public List<string> MapGroups { get; set; } = new List<string>() { "mg_active", "mg_comp" };
        public bool InVotes { get; set; } = true; // false = left out of votes, !nominate, !changemode and random picks. Admins can still choose it
        public bool InRotation { get; set; } = true; // false = mode rotation never picks it. Schedules can still use it
        public int MinPlayers { get; set; } = 0; // Player votes, !nominate and random picks offer it only with at least this many players. 0 = no limit. Choosing it by name (admins) ignores it
        public int MaxPlayers { get; set; } = 0; // ...and at most this many. 0 = no limit
    }

    public class WarmupModeEntry
    {
        public string Name { get; set; } = "Deathmatch";
        public string Config { get; set; } = "warmup/dm.cfg";
    }

    // Define map chooser settings
    public class MapChooserSettings
    {
        public bool GeneratePools { get; set; } = true; // Writes cfg/GGMCmaps.json: one GG1 pool per mode from its map groups
        public int TriggerSecondsBeforeEnd { get; set; } = 60; // Time-limited modes: start GG1's vote this many seconds before the end
        public int TriggerKillsBeforeEnd { get; set; } = 13; // Arms race: start GG1's vote when the leader has this many kills
        public bool Rtv { get; set; } = true; // Lets players use !rtv and !nominate. Off doesn't affect end-of-map votes or rotations
        public bool ModesInVotes { get; set; } = true; // One random other mode offered in votes and !nominate, reshuffled every map
        public bool NextMapMessages { get; set; } = true; // GameModeManager announces the next map or mode as a notification and a chat line, instead of GG1MapChooser's chat and center messages
    }

    // Define admin panel settings
    public class AdminPanelSettings
    {
        public bool Enabled { get; set; } = true; // Adds a Game Modes section to CS2-SimpleAdmin's menu when it's installed, opening the !modes, !maps, !settings and !warmup menus
        public string CommandMenus { get; set; } = "default"; // What !maps, !modes, !settings and !warmup open: "default" = GameModeManager's own menus, "admin" = the same pages in CS2-SimpleAdmin's admin panel, or the default menus when it isn't loaded
    }

    // Define notification settings
    public class NotificationSettings
    {
        public bool Enabled { get; set; } = true; // Shows a PanoramaMenuManager notification, in the player's language, for messages about their own action (language set, vote cast, can't vote, map not found). Needs "Notifications": true in MenuManagerCore.json
        public bool Chat { get; set; } = true; // Also prints those messages in chat. PanoramaMenuManager can't tell when a notification isn't shown (turned off in !menu, menu files not loaded yet), so turn this off only if every player sees them
    }

    // Define map settings
    public class MapSettings
    {
        public int Delay { get; set; } = 5; // Map change delay in seconds
        public string Default { get; set; } = "de_dust2"; // Default map on server start
    }

    // Define vote settings
    public class VoteSettings
    {
        public bool Enabled { get; set; } = false; // Enables player votes (!changemode, !changesetting)
        public bool GameModes { get; set; } = false; // Enables vote to change game mode
        public bool GameSettings { get; set; } = false; // Enables vote to change game setting
        public string Style { get; set; } = "menu"; // "menu" = PanoramaMenu Yes/No menu, "native" = the game's F1/F2 vote panel
        public int Percentage { get; set; } = 51; // Percent of eligible players that must vote yes
        public int Duration { get; set; } = 30; // Vote duration in seconds
        public int MinPlayers { get; set; } = 1; // Minimum eligible players to start a vote
        public int Cooldown { get; set; } = 60; // Seconds before the same player can start another vote
        public bool AllowSpectators { get; set; } = false; // Spectators can vote (and count towards the percentage)
        public bool AllowInWarmup { get; set; } = false; // Allows votes during warmup
        public string? NativeTitleToken { get; set; } = ""; // Native panel title for setting votes, from platform_english.txt on every player's PC. Empty = setting votes use the menu. Maps and modes always use "Change current level to X?"
        public bool NativeQuestions { get; set; } = false; // !vote questions on the F1/F2 panel too (needs NativeTitleToken). false = the menu
    }

    // Define game settings
    public class GameSettings
    {
        public bool Enabled { get; set; } = true; // Enable game settings
        public string Folder { get; set; } = "settings"; // Default settings folder
        public List<string> Hidden { get; set; } = new(); // Settings left out, by name ("Surf") or file name without enable_/disable_ ("surf"): cfgs in the folder that are really modes
    }

    // Define action settings
    public class ActionSettings
    {
        public bool Enabled { get; set; } = true; // !actions and the admin panel's Actions page, from the cfgs in Folder
        public string Folder { get; set; } = "actions"; // In the cfg folder. Each subfolder is a group
        public bool Rounds { get; set; } = true; // The Actions menu's Rounds page: pause and unpause, timeouts, and replaying or going back to a round (the game's round backups)
        public string RoundsPermission { get; set; } = "@css/generic"; // The flag the Rounds page needs
    }

    // Define command settings
    public class CommandSettings
    {
        public bool Maps { get; set; } = true; // Enables or disables !maps admin command
        public bool Mode { get; set; } = true; // Enables or disables !mode admin command
        public bool Modes { get; set; } = true; // Enables or disables !modes admin command 
        public bool TimeLimit { get; set; } = true; // Enables or disables !timelimit admin command
    }

    public class WarmupSettings
    {
        public bool Enabled { get; set; } = true; // Enables or disables warmup
        public float Time { get; set; } = 60; // Warmup length in seconds. 0 = whatever mp_warmuptime is
        public bool PerMap { get; set; } = false; // Enables or disables per map warmup
        public int MinPlayers { get; set; } = 0; // Warmup waits (its timer paused) until this many players are on a team. 0 = it doesn't wait. A mode or map cfg can set it: css_warmup_minplayers <n>
        public bool Ready { get; set; } = false; // Players type !ready; warmup ends once ReadyPercent of them are. A mode or map cfg can set it: css_warmup_ready <true|false>
        public int ReadyPercent { get; set; } = 100; // Share of players on a team who must be ready
        public WarmupModeEntry Default { get; set; } = new WarmupModeEntry() { Name = "Deathmatch", Config = $"warmup/dm.cfg" }; // Default warmup mode
        public List<WarmupModeEntry> List { get; set; } = new List<WarmupModeEntry>()
        {
            new WarmupModeEntry() { Name = "Deathmatch", Config = $"warmup/dm.cfg"},
            new WarmupModeEntry() { Name = "Knives Only", Config = $"warmup/knives_only.cfg"},
            new WarmupModeEntry() { Name = "Scoutz Only", Config = $"warmup/scoutz_only.cfg"}
        };
    }
    public class RotationSettings
    {
        public bool Enabled { get; set; } = true; // Enables game rotations
        public bool WhenServerEmpty { get; set; } = false; // Enables rotation on server empty. 
        public int CustomTimeLimit { get; set; } = 600; // Sets custom time limit in seconds for rotation when server empty
        public bool ModeRotation { get; set; } = false; // Enables game mode rotations
        public int ModeInterval { get; set; } = 4; // Changes mode every x map rotations
        public string ModeVote { get; set; } = "random"; // When the mode changes: "random" skips the map vote and picks a mode, "vote" makes every vote on that map list only modes
        public bool CountSkippedMaps { get; set; } = false; // Maps left early (RTV, an admin's map change) count toward ModeInterval too
        public int RecentModes { get; set; } = 2; // Random mode picks and mode votes skip the last this many modes played, when others are left. 0 = only the current one
        [System.Text.Json.Serialization.JsonIgnore]
        public bool VoteForMode => ModeVote.Equals("vote", StringComparison.OrdinalIgnoreCase);
        public bool ModeSchedules { get; set; } = false; // Enables or disables mode schedules
        public List<ScheduleEntry> Schedule { get; set; } = new List<ScheduleEntry>()
        {
            new ScheduleEntry() { Time = "10:00", Mode = "Casual" },
            new ScheduleEntry() { Time = "15:00", Mode = "Practice" },
            new ScheduleEntry() { Time = "17:00", Mode = "Competitive" }
        }; // Schedule options
    }

    // Define web panel settings
    // cs2-store, when it's installed
    public class StoreSettings
    {
        public string VipFlag { get; set; } = "@css/vip"; // Who can buy items marked "viponly": "true" in cs2-store.json, besides VIPCore's VIPs. Empty: only VIPCore's
        public MissionCreditSettings MissionCredits { get; set; } = new();
    }

    public class MissionCreditSettings
    {
        public bool Enabled { get; set; } = false; // Finished K4-System missions also give store credits (needs K4-System on MySQL or MariaDB). Rank points stay as they are
        public int Easy { get; set; } = 50; // 0: none
        public int Medium { get; set; } = 100;
        public int Hard { get; set; } = 200;
        public int Weekly { get; set; } = 500;
    }

    // The optional GameModeManager web panel (a separate program; its wiki's Installation page sets it up). This server connects out to it over a
    // WebSocket, so no port is opened here. The token and Cloudflare Access keys are in SecretsFile, never in this file.
    public class PanelSettings
    {
        public bool Enabled { get; set; } = false; // Connects to the web panel
        public string Url { get; set; } = "wss://agent.example.com/agent"; // The panel's agent address (its Cloudflare Tunnel hostname)
        public string ServerName { get; set; } = "Production"; // Shown in the panel's log; the token decides which server this is
        public string SecretsFile { get; set; } = "panel-secrets.json"; // Next to this file: { "Token", "AccessClientId", "AccessClientSecret" }. Keep it out of git
        public bool Console { get; set; } = false; // The panel's console (panel admins and @css/rcon admins), through this server's own RCON on 127.0.0.1. Off unless turned on here; also needs -usercon and rcon_password
        public string PublicAddress { get; set; } = ""; // ip:port players connect to (the panel's Connect button). Empty: net_public_adr or ip and hostport, when public
        public bool PluginData { get; set; } = true; // The panel's Moderation page: read CS2-SimpleAdmin's own database (bans, mutes, warnings), read only, with its own settings
        public bool DatabaseTls { get; set; } = false; // PluginData: only read the database over an encrypted connection. false: encrypted when the database offers it
        public bool SkinPicker { get; set; } = true; // The panel's Skins page (off in the panel until its owner turns it on): players pick their own WeaponPaints skins. Needs PluginData, and writes to WeaponPaints' own database (the signed-in player's rows only). Valve bans the login tokens of servers that give players items they don't own
        public bool Store { get; set; } = true; // The panel's Store page (off in the panel until its owner turns it on): players use their own cs2-store credits and items. Needs PluginData
        public bool Countries { get; set; } = true; // The panel's "Player countries": each player's country, looked up on this server from their IP in DB-IP's free database (downloaded monthly next to this plugin). Only the two-letter country code is sent; IP addresses never leave the server
        public List<string> Allow { get; set; } = new() { "all" }; // What the panel may do on this server, on top of each admin's flags: "all", or groups (maps, settings, actions, warmup, rounds, rotation, matchzy, server, plugins, moderation, console, lists, skins, store). Others are refused; the status and roles are always read
    }

    // Define game mode settings
    public class GameModeSettings
    {
        public ModeEntry Default { get; set; } = new ModeEntry() { Name = "Casual", Config = "casual.cfg", MapGroups = new List<string>() { "mg_active", "mg_comp" } }; // Default mode on server start
        public string MapGroupFile { get; set; } = "gamemodes_server.txt"; // Default game modes and map groups file

        public bool InVotes(string mode) => List.FirstOrDefault(entry => entry.Name.Equals(mode, StringComparison.OrdinalIgnoreCase))?.InVotes != false;
        public bool InRotation(string mode) => List.FirstOrDefault(entry => entry.Name.Equals(mode, StringComparison.OrdinalIgnoreCase))?.InRotation != false;
        public ModeEntry? Entry(string mode) => List.FirstOrDefault(entry => entry.Name.Equals(mode, StringComparison.OrdinalIgnoreCase));

        public List<ModeEntry> List { get; set; } = new List<ModeEntry>()
        {
            new ModeEntry() { Name = "45", Config = "45.cfg", DefaultMap = "3276886893", MapGroups = new List<string>(){"mg_45"} },
            new ModeEntry() { Name = "1v1", Config = "1v1.cfg", DefaultMap = "3070253400", MapGroups = new List<string>(){"mg_1v1"}},
            new ModeEntry() { Name = "Armsrace", Config = "ar.cfg", DefaultMap = "ar_pool_day", MapGroups = new List<string>(){"mg_gg"}},
            new ModeEntry() { Name = "Awp", Config = "awp.cfg", DefaultMap = "3142070597", MapGroups = new List<string>(){"mg_awp"}},
            new ModeEntry() { Name = "Aim", Config = "aim.cfg", DefaultMap = "3084291314", MapGroups = new List<string>(){"mg_aim"}},
            new ModeEntry() { Name = "Battle", Config = "battle.cfg", DefaultMap = "3070253400", MapGroups = new List<string>(){"mg_battle"}},
            new ModeEntry() { Name = "Battle Royale", Config = "br.cfg", DefaultMap = "3070253400", MapGroups = new List<string>(){"mg_battleroyale"}},
            new ModeEntry() { Name = "Bhop", Config = "bhop.cfg", DefaultMap = "3088973190", MapGroups = new List<string>(){"mg_bhop"}},
            new ModeEntry() { Name = "Casual", Config = "casual.cfg", DefaultMap = "de_dust2", MapGroups = new List<string>(){"mg_active", "mg_comp"} },
            new ModeEntry() { Name = "Casual 1.6", Config = "Casual-1.6.cfg", DefaultMap = "3212419403", MapGroups = new List<string>(){"mg_Casual-1.6"} },
            new ModeEntry() { Name = "Competitive", Config = "comp.cfg", DefaultMap = "de_dust2", MapGroups = new List<string>(){"mg_active", "mg_comp"}},
            new ModeEntry() { Name = "Course", Config = "course.cfg", DefaultMap = "3070455802", MapGroups = new List<string>(){"mg_course"}},
            new ModeEntry() { Name = "Deathmatch", Config = "dm.cfg", DefaultMap = "de_mirage", MapGroups = new List<string>(){"mg_dm"}},
            new ModeEntry() { Name = "Deathmatch (Valve)", Config = "dm-valve.cfg", DefaultMap = "de_mirage", MapGroups = new List<string>(){"mg_dm"}},
            new ModeEntry() { Name = "Deathrun", Config = "deathrun.cfg", DefaultMap = "3164611860", MapGroups = new List<string>(){"mg_deathrun"}},
            new ModeEntry() { Name = "Executes", Config = "executes.cfg", DefaultMap = "de_mirage", MapGroups = new List<string>(){"mg_comp"}},
            new ModeEntry() { Name = "GG", Config = "gg.cfg", DefaultMap = "ar_pool_day", MapGroups = new List<string>(){"mg_gg"}},
            new ModeEntry() { Name = "HE Only", Config = "he.cfg", DefaultMap = "3089842427", MapGroups = new List<string>(){"mg_he"}},
            new ModeEntry() { Name = "Hide N Seek", Config = "hns.cfg", DefaultMap = "3097563690", MapGroups = new List<string>(){"mg_hns"}},
            new ModeEntry() { Name = "KreedZ", Config = "kz.cfg", DefaultMap = "3086304337", MapGroups = new List<string>(){"mg_kz"}},
            new ModeEntry() { Name = "Minigames", Config = "minigames.cfg", DefaultMap = "3082120895", MapGroups = new List<string>(){"mg_minigames"}},
            new ModeEntry() { Name = "Practice", Config = "prac.cfg", DefaultMap = "de_dust2", MapGroups = new List<string>(){"mg_comp"}},
            new ModeEntry() { Name = "Prefire", Config = "prefire.cfg", DefaultMap = "de_inferno", MapGroups = new List<string>(){"mg_comp"} },
            new ModeEntry() { Name = "Retakes", Config = "retake.cfg", DefaultMap = "de_dust2", MapGroups = new List<string>(){"mg_comp"}},
            new ModeEntry() { Name = "ScoutzKnivez", Config = "scoutzknivez.cfg", DefaultMap = "3073929825", MapGroups = new List<string>(){"mg_scoutzknivez"}},
            new ModeEntry() { Name = "Surf", Config = "surf.cfg", DefaultMap = "3082548297", MapGroups = new List<string>(){"mg_surf"}},
            new ModeEntry() { Name = "Soccer", Config = "soccer.cfg", DefaultMap = "3070198374", MapGroups = new List<string>(){"mg_soccer"}},
            new ModeEntry() { Name = "Tournament", Config = "tournament.cfg", DefaultMap = "de_dust2", MapGroups = new List<string>(){"mg_active"}},
            new ModeEntry() { Name = "Wingman", Config = "wingman.cfg", DefaultMap = "de_memento", MapGroups = new List<string>(){"mg_active", "mg_comp"}},
        };
    }

    // Define configuration class
    public class Config : IBasePluginConfig
    {
        public int Version { get; set; } = 19;
        public string WorkshopAddon { get; set; } = "3831211166"; // Workshop IDs (comma separated) of the addons with the menus' panorama files, added to MultiAddonManager's list. Empty = you load them yourself
        public MapSettings Maps { get; set; } = new();
        public VoteSettings Votes { get; set; } = new();
        public MapChooserSettings MapChooser { get; set; } = new();
        public AdminPanelSettings AdminPanel { get; set; } = new();
        public NotificationSettings Notifications { get; set; } = new();
        public GameSettings Settings { get; set; } = new();
        public ActionSettings Actions { get; set; } = new();
        public WarmupSettings Warmup { get; set; } = new();
        public CommandSettings Commands { get; set; } = new();
        public RotationSettings Rotation { get; set; } = new();
        public GameModeSettings GameModes { get; set; } = new();
        public StoreSettings Store { get; set; } = new();
        public PanelSettings Panel { get; set; } = new();
        private const int DefaultCustomTimeLimit = 600;

        // The first setting that is null but can't be ("Votes.Style", "GameModes.List[2].Name"), or null when there's none
        internal static string? EmptySetting(object section, string path)
        {
            var nullability = new NullabilityInfoContext();
            foreach (PropertyInfo property in section.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && p.GetIndexParameters().Length == 0))
            {
                string name = path + property.Name;
                object? value = property.GetValue(section);
                if (value == null)
                {
                    if (!property.PropertyType.IsValueType && nullability.Create(property).ReadState == NullabilityState.NotNull)
                        return name;
                    continue;
                }
                IEnumerable<(object? Value, string Name)> parts = value is string || property.PropertyType.IsValueType ? Enumerable.Empty<(object?, string)>()
                    : value is IEnumerable list ? list.Cast<object?>().Select((item, index) => (item, $"{name}[{index}]")) : new[] { ((object?)value, name) };
                foreach (var (part, partName) in parts)
                {
                    if (part == null)
                        return partName;
                    if (part.GetType().Assembly == typeof(Config).Assembly && EmptySetting(part, partName + ".") is string empty)
                        return empty;
                }
            }
            return null;
        }

        // The checks that only need the config itself. tools/ConfigCheck runs these on Kus's config.
        public void Validate(ILogger logger)
        {
            // "Votes": null, or a section left empty, would end in an error that names nothing
            if (EmptySetting(this, "") is string empty)
            {
                logger.LogError("Invalid: {Setting} in GameModeManager.json is null. Give it a value, or take it out to use the default.", empty);
                throw new Exception($"Invalid: {empty} is null.");
            }

            // Maps settings
            if (String.IsNullOrEmpty(Maps.Default))
            {
                logger.LogError("Invalid: Default map must not be empty.");
                throw new Exception("Invalid: Default map must not be empty.");
            }
            if (Maps.Delay < 0)
            {
                logger.LogError("Invalid: Maps Delay cannot be negative.");
                throw new Exception("Invalid: Maps Delay cannot be negative.");
            }

            // Game mode settings
            if (GameModes.List.Count == 0)
            {
                logger.LogError("Undefined: Game modes list cannot be empty.");
                throw new Exception("Undefined: Game modes list cannot be empty.");
            }

            if (GameModes.Default == null)
            {
                logger.LogError("Invalid: Default game mode must not be empty.");
                throw new Exception("Invalid: Default game mode must not be empty.");
            }

            // A duplicate name stops the plugin loading when the modes are added
            HashSet<string> modeNames = new(StringComparer.OrdinalIgnoreCase);
            foreach (ModeEntry mode in GameModes.List)
            {
                if (!modeNames.Add(mode.Name))
                {
                    logger.LogError("Invalid: Game mode \"{Name}\" is listed twice.", mode.Name);
                    throw new Exception($"Invalid: Game mode \"{mode.Name}\" is listed twice.");
                }
            }
            if (!modeNames.Contains(GameModes.Default.Name))
                logger.LogWarning("Default game mode \"{Name}\" isn't in the game modes list.", GameModes.Default.Name);

            // Admin command menus
            if (!AdminPanel.CommandMenus.Equals("default", StringComparison.OrdinalIgnoreCase) && !AdminPanel.CommandMenus.Equals("admin", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("AdminPanel.CommandMenus \"{Value}\" isn't \"default\" or \"admin\": using \"default\".", AdminPanel.CommandMenus);
                AdminPanel.CommandMenus = "default";
            }

            // Rotation settings
            if (Rotation.ModeSchedules == true)
            {
                if (Rotation.Schedule.Count <= 0)
                {
                    logger.LogError("Invalid: Schedule cannot be empty");
                    throw new Exception("Invalid: Schedule cannot be empty");
                }
                foreach (ScheduleEntry entry in Rotation.Schedule)
                {
                    if (!DateTime.TryParse(entry.Time, out _))
                    {
                        logger.LogError("Invalid: Schedule time \"{Time}\" isn't a time, like \"15:00\".", entry.Time);
                        throw new Exception($"Invalid: Schedule time \"{entry.Time}\" isn't a time, like \"15:00\".");
                    }
                    if (!modeNames.Contains(entry.Mode))
                        logger.LogWarning("Schedule mode \"{Mode}\" isn't in the game modes list, so {Time} won't change anything.", entry.Mode, entry.Time);
                }

                // Rotating the mode every few maps would move the server off its schedule. Admins can still turn it on from the admin menu.
                if (Rotation.ModeRotation)
                {
                    logger.LogWarning("Rotation ModeRotation and ModeSchedules are both on: using the schedule, and turning ModeRotation off.");
                    Rotation.ModeRotation = false;
                }
            }
            // 0 seconds would rotate an empty server every frame. Only the empty server's rotation uses it, so it's a warning.
            if (Rotation.CustomTimeLimit <= 0)
            {
                logger.LogWarning("Rotation CustomTimeLimit {Value} isn't above 0: using {Default} seconds.", Rotation.CustomTimeLimit, DefaultCustomTimeLimit);
                Rotation.CustomTimeLimit = DefaultCustomTimeLimit;
            }
            if (Rotation.ModeInterval <= 0)
            {
                logger.LogError("Invalid: Rotation ModeInterval must be greater than 0.");
                throw new Exception("Invalid: Rotation ModeInterval must be greater than 0.");
            }
            if (!Rotation.ModeVote.Equals("random", StringComparison.OrdinalIgnoreCase) && !Rotation.VoteForMode)
            {
                logger.LogWarning("Rotation ModeVote \"{Value}\" isn't \"random\" or \"vote\": using \"random\".", Rotation.ModeVote);
                Rotation.ModeVote = "random";
            }

            // Map chooser settings
            if (MapChooser.TriggerSecondsBeforeEnd < 0 || MapChooser.TriggerKillsBeforeEnd < 0)
            {
                logger.LogError("Invalid: MapChooser values cannot be negative.");
                throw new Exception("Invalid: MapChooser values cannot be negative.");
            }

            // Vote settings
            if (!Votes.Style.Equals("menu", StringComparison.OrdinalIgnoreCase) && !Votes.Style.Equals("native", StringComparison.OrdinalIgnoreCase))
            {
                // 1.0.x configs say "center" or "chat" here, and shouldn't stop the plugin loading
                logger.LogWarning("Votes Style \"{Style}\" isn't available: using \"menu\". Use \"menu\" or \"native\".", Votes.Style);
                Votes.Style = "menu";
            }
            if (Votes.Percentage <= 0 || Votes.Percentage > 100)
            {
                logger.LogError("Invalid: Votes Percentage must be between 1 and 100.");
                throw new Exception("Invalid: Votes Percentage must be between 1 and 100.");
            }
            if (Votes.Duration <= 0)
            {
                logger.LogError("Invalid: Votes Duration must be greater than 0.");
                throw new Exception("Invalid: Votes Duration must be greater than 0.");
            }
            if (Votes.MinPlayers < 0 || Votes.Cooldown < 0)
            {
                logger.LogError("Invalid: Votes MinPlayers and Cooldown cannot be negative.");
                throw new Exception("Invalid: Votes MinPlayers and Cooldown cannot be negative.");
            }

            // Mode player limits: a wrong one only keeps a mode out of votes, so it's a warning
            foreach (ModeEntry entry in GameModes.List)
            {
                if (entry.MinPlayers < 0 || entry.MaxPlayers < 0 || (entry.MaxPlayers > 0 && entry.MaxPlayers < entry.MinPlayers))
                {
                    logger.LogWarning("Mode {Mode}: MinPlayers {Min} and MaxPlayers {Max} don't make sense, so it has no player limit.", entry.Name, entry.MinPlayers, entry.MaxPlayers);
                    entry.MinPlayers = 0;
                    entry.MaxPlayers = 0;
                }
            }
            if (Rotation.RecentModes < 0)
                Rotation.RecentModes = 0;

            // Warmup settings
            if (Warmup.Time < 0)
            {
                logger.LogError("Invalid: Warmup Time cannot be negative.");
                throw new Exception("Invalid: Warmup Time cannot be negative.");
            }
            // 0 would end ready-up with nobody ready, over 100 never. css_warmup_ready takes 1 to 100 as well.
            if (Warmup.ReadyPercent < 1 || Warmup.ReadyPercent > 100)
            {
                logger.LogWarning("Warmup ReadyPercent {Value} isn't from 1 to 100: using 100.", Warmup.ReadyPercent);
                Warmup.ReadyPercent = 100;
            }

            // Config version check
            if (Version < 12)
            {
                throw new Exception("Your config file is too old, please backup and remove it from addons/counterstrikesharp/configs/plugins/GameModeManager to recreate it");
            }
        }
    }

    // Define plugin class for parsing config
    public partial class Plugin : IPluginConfig<Config>
    {
        public required Config Config { get; set; }

        // Perform error checking
        public void OnConfigParsed(Config _config)
        {
            _config.Validate(Logger);

            // Settings added since the file was written show up in it, with their defaults
            ConfigUpgrade.Run(ModuleName, _config, Logger);

            // Game Settings: a missing folder is made, so the plugin still loads (with no settings until it has cfgs)
            if (_config.Settings.Enabled)
                ConfigFiles.EnsureSettingsFolder(Path.Combine(PluginState.GameController.ConfigDirectory, _config.Settings.Folder), Logger);

            // Game mode settings: every mode is built from this file's map groups, so there's no running without it. Nothing
            // safe to fall back on: with no map groups there'd be no modes, and GG1's map pools would be written empty.
            string mapGroupFile = Path.Join(PluginState.GameController.GameDirectory, _config.GameModes.MapGroupFile);
            if (!File.Exists(mapGroupFile))
            {
                Logger.LogError("Can't find the map group file {File}. GameModeManager can't load without it: it builds its modes from that file's map groups. Add the file there, or set GameModes.MapGroupFile in GameModeManager.json to your map group file (a path in the csgo folder).", mapGroupFile);
                throw new Exception($"Can't find the map group file {mapGroupFile}");
            }
            // The same for a file with a typo in it: going on would leave a server with no modes. Some typos near its top still
            // parse, but as a file without map groups.
            try
            {
                if (MapGroupFile.Parse(File.ReadAllText(mapGroupFile))?.Any(group => group.Maps is { Count: > 0 }) != true)
                    throw new InvalidDataException("no \"mapgroups\" block with maps in it was found.");
            }
            catch (Exception ex)
            {
                Logger.LogError("Can't read the map group file {File}: {Message} Look for a missing quote or brace near your last change. GameModeManager can't load without its map groups.", mapGroupFile, ex.Message);
                throw new Exception($"Can't read the map group file {mapGroupFile}: {ex.Message}");
            }
            _config.GameModes.MapGroupFile = mapGroupFile;

            // Set config
            Config = _config;

            // Load dependencies
            _dependencyManager.OnConfigParsed(_config);
        }
    }
}