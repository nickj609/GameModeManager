// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Commands;

// Declare namespace
namespace GameModeManager.Diagnostics
{
    // Define class
    // css_gmm_status: what GameModeManager found on this server, so a problem report can start from one command. It's for server
    // owners reading a console, so it's in English like the log.
    public class StatusCommand : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private PluginState _pluginState;
        private AdminPanel _adminPanel;
        private MapChooserBridge _mapChooser;
        private SettingStates _settingStates;
        private Config _config = new Config();

        // Define class constructor
        public StatusCommand(PluginState pluginState, AdminPanel adminPanel, MapChooserBridge mapChooser, SettingStates settingStates)
        {
            _settingStates = settingStates;
            _adminPanel = adminPanel;
            _mapChooser = mapChooser;
            _pluginState = pluginState;
        }

        // Define class properties
        private string _version = "";

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _version = plugin.ModuleVersion;
            plugin.AddCommand("css_gmm_status", "Shows what GameModeManager found on this server.", OnStatusCommand);
        }

        // Define command handler
        [RequiresPermissions("@css/cvar")]
        [CommandHelper(whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
        public void OnStatusCommand(CCSPlayerController? player, CommandInfo command)
        {
            foreach (string line in BuildStatus())
                command.ReplyToCommand(line);
        }

        // Define class methods
        private List<string> BuildStatus()
        {
            RotationSettings rotation = _config.Rotation;
            return new List<string>
            {
                $"GameModeManager {_version} on CounterStrikeSharp {CounterStrikeSharp.API.Api.GetVersionString()}",
                $"CounterStrikeSharp's plugin and admin lists: {(CssInternals.Binding.Complete ? "found" : CssInternals.Binding.Status())}",
                $"Mode: {_pluginState.Game.CurrentMode.Name} ({_pluginState.Game.Modes.Count} modes loaded), map: {_pluginState.Game.CurrentMap.Name}",
                $"Map list: {_mapChooser.ActivePoolMaps} maps for {_mapChooser.ActiveMode}",
                $"PanoramaMenuManager: {(MenuFactory.Api != null ? "found" : "MISSING, menus are off")}",
                $"GG1MapChooser: {_mapChooser.MapChooserStatus}",
                $"PMM_GG1MapChooser: {_mapChooser.VotePanelStatus}",
                $"PMM_SimpleAdmin: {SimpleAdminArrows.Status()}",
                $"Workshop addon: {AddonStatus()}",
                $"CS2-SimpleAdmin section: {_adminPanel.Status()}",
                $"MatchZy: {MatchZyMatch.Status()}",
                $"cs2-store: {StoreLink.Status()}, VIPCore: {VipCoreLink.Status()}",
                $"RTV and nominate: {OnOff(_config.MapChooser.Rtv)}, in this mode: {OnOff(_pluginState.Game.RtvInMode)}, modes in votes: {OnOff(_config.MapChooser.ModesInVotes)}, player votes: {OnOff(_config.Votes.Enabled)} ({_config.Votes.Style})",
                $"Rotation: maps {OnOff(_pluginState.Game.RotationsEnabled)}, modes {OnOff(rotation.ModeRotation)} (every {rotation.ModeInterval}, {rotation.ModeVote}, skipped maps count: {OnOff(rotation.CountSkippedMaps)}), schedules {OnOff(rotation.ModeSchedules)}, when empty {OnOff(rotation.WhenServerEmpty)}",
                $"Mode rotation now: {_pluginState.Game.MapRotations} map(s) counted, this map ends with a mode change: {(_mapChooser.ModeChangeDue() ? (_mapChooser.ModesOnly ? "yes, by vote" : "yes, random") : "no")}",
                $"Next map messages: {(_config.MapChooser.NextMapMessages ? "GameModeManager's" : "GG1MapChooser's")}",
                $"Settings: {SettingsStatus()}",
                $"Mode cfgs: {ConfigsStatus()}"
            };
        }

        // Read now, so a cfg that was added or taken away since the load counts
        private string ConfigsStatus()
        {
            var modes = _pluginState.Game.Modes.Values.Concat(_pluginState.Game.WarmupModes.Values);
            List<string> missing = WarmupSnapshot.MissingConfigs(modes, WarmupSnapshot.ReadCfg);
            return missing.Count == 0 ? "found" : $"MISSING for {string.Join(", ", missing)}";
        }

        // How many settings are on and off now, and which ones show no state (their cfg files set nothing that can be checked)
        private string SettingsStatus()
        {
            var states = _pluginState.Game.Settings.Values.Select(setting => (setting.Name, State: _settingStates.Get(setting))).ToList();
            int Count(SettingState state) => states.Count(s => s.State == state);
            string Names(SettingState state) => string.Join(", ", states.Where(s => s.State == state).Select(s => s.Name));
            string text = $"{Count(SettingState.On)} on, {Count(SettingState.Off)} off";
            if (Count(SettingState.Mixed) > 0)
                text += $", tied (shown as off): {Names(SettingState.Mixed)}";
            if (Count(SettingState.Unknown) > 0)
                text += $", nothing to check (Enable/Disable page): {Names(SettingState.Unknown)}";
            return text;
        }

        private string AddonStatus()
        {
            string[] ids = _config.WorkshopAddon.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (ids.Length == 0)
                return "none set, so the server loads its own";

            var list = ConVar.Find("mm_extra_addons");
            if (list == null)
                return "MISSING MultiAddonManager, so menus won't display";

            var missing = ids.Except(list.StringValue.Split(',', StringSplitOptions.TrimEntries)).ToList();
            return missing.Count == 0 ? $"{string.Join(", ", ids)} listed" : $"{string.Join(", ", missing)} NOT in mm_extra_addons yet";
        }

        private static string OnOff(bool on)
        {
            return on ? "on" : "off";
        }
    }
}
