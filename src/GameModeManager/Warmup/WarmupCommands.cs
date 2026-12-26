// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using MenuManager;

// Declare namespace
namespace GameModeManager.Warmup
{
    // Define class
    public class WarmupCommand : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private PluginState _pluginState;
        private WarmupMenus _warmupMenus;
        private WarmupManager _warmupManager;
        private Config _config = new Config();
        private ILogger<WarmupCommand> _logger;
        private StringLocalizer _localizer;
        private AdminPanel _adminPanel;


        // Define class constructor
        public WarmupCommand(AdminPanel adminPanel, WarmupMenus warmupMenus, WarmupManager warmupManager, PluginState pluginState, StringLocalizer localizer, ILogger<WarmupCommand> logger)
        {
            _adminPanel = adminPanel;
            _localizer = localizer;
            _logger = logger;
            _pluginState = pluginState;
            _warmupMenus = warmupMenus;
            _warmupManager = warmupManager;
        }

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            if(_config.Warmup.Enabled)
            {
                plugin.AddCommand("css_warmup", "Displays the warmup menu.", OnWarmupCommand);
                plugin.AddCommand("css_endwarmup", "Ends warmup.", OnEndWarmupCommand);
                plugin.AddCommand("css_startwarmup", "Starts warmup.", OnStartWarmupCommand);
                plugin.AddCommand("css_warmupmode", "Sets current warmup mode.", OnWarmupModeCommand);
            }
        }

        // Define command handlers
        [RequiresPermissions("@css/cvar")]
        [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
        public void OnWarmupCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (LeftToMatchZy(player, command))
                return;
            if (player != null && !_adminPanel.Open(player, "warmup"))
                _warmupMenus.MainMenu?.Open(player);
        }

        [CommandHelper(minArgs: 1, usage: "<mode>",whoCanExecute: CommandUsage.SERVER_ONLY)]
        public void OnWarmupModeCommand(CCSPlayerController? player, CommandInfo command)
        {
            if(player == null)
            {
                if (!GameRules.ArmsRace)
                {
                    if(_warmupManager.ScheduleWarmup(command.ArgByIndex(1)))
                        _logger.LogInformation($"Warmup Mode: Warmup scheduled.");
                    else
                        _logger.LogError($"Warmup Mode: {command.ArgByIndex(1)} cannot be found.");
                }
                else
                {
                    _logger.LogWarning("Warmup Mode: Warmup cannot be scheduled in ArmsRace mode.");
                }
            }
        }

        // An admin, or the server: its console, a cfg or RCON
        [RequiresPermissions("@css/cvar")]
        [CommandHelper(minArgs: 0, usage: "[mode]", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
        public void OnStartWarmupCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (LeftToMatchZy(player, command))
                return;
            if (GameRules.ArmsRace)
            {
                PlayerFeedback.Reply(command, player, _localizer, "notify.warmup", MenuNotice.Warning, "warmup.armsrace");
                return;
            }

            IMode? mode = _pluginState.Game.WarmupMode;
            if (command.ArgCount > 1 && !_pluginState.Game.WarmupModes.TryGetValue(command.ArgByIndex(1), out mode))
            {
                PlayerFeedback.Reply(command, player, _localizer, "notify.warmup", MenuNotice.Warning, "warmup.mode-not-found", command.ArgByIndex(1));
                return;
            }
            if (!_warmupManager.RunWarmup(mode))
            {
                PlayerFeedback.Reply(command, player, _localizer, "notify.warmup", MenuNotice.Warning, "general.validation.map-changing");
                return;
            }
            Started(player, command, "admin.done.warmup-started", mode.Name);
        }

        [RequiresPermissions("@css/cvar")]
        [CommandHelper(whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
        public void OnEndWarmupCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (LeftToMatchZy(player, command))
                return;

            // GameModeManager's own warmup announces its end to everyone; the game's warmup ends without a message
            if (_pluginState.Game.WarmupRunning)
            {
                _warmupManager.EndWarmup();
                Started(player, command, "admin.done.warmup-ended");
                return;
            }
            _pluginState.Game.WarmupScheduled = false;
            Server.ExecuteCommand("mp_warmup_end");
            PlayerFeedback.Reply(command, player, _localizer, "notify.warmup", MenuNotice.Success, "admin.done.warmup-ended");
        }

        // An admin gets the notification alone, as everyone reads it in chat. The console reads no chat.
        private void Started(CCSPlayerController? player, CommandInfo command, string key, params object[] args)
        {
            if (player != null)
                PlayerFeedback.Notify(player, _localizer, "notify.warmup", MenuNotice.Success, key, args);
            else
                PlayerFeedback.Reply(command, player, _localizer, "notify.warmup", MenuNotice.Success, key, args);
        }

        // MatchZy runs its own warmup and ready-up, so while it's loaded an admin's warmup commands point to !matchzy instead
        // (its Match controls start the match). Server commands from cfgs aren't affected.
        private bool LeftToMatchZy(CCSPlayerController? player, CommandInfo command)
        {
            if (player == null || !MatchZyMatch.Loaded)
                return false;
            PlayerFeedback.Reply(command, player, _localizer, "notify.warmup", MenuNotice.Warning, "warmup.matchzy");
            return true;
        }
    }
}