// Included libraries
using GameModeManager.Shared;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Core.Capabilities;
using Microsoft.Extensions.DependencyInjection;
using static CounterStrikeSharp.API.Core.Listeners;

// Declare namespace
namespace GameModeManager
{
    // Create class to load dependencies
    public class PluginDependencyInjection : IPluginServiceCollection<Plugin>
    {
        public void ConfigureServices(IServiceCollection serviceCollection)
        {
            var di = new DependencyManager<Plugin, Config>();
            di.LoadDependencies(typeof(Plugin).Assembly);
            di.AddIt(serviceCollection);
            serviceCollection.AddScoped<StringLocalizer>();
        }
    }
    // Define plugin class
    // An older CounterStrikeSharp says so in one line, instead of failing on a missing method
    [MinimumApiVersion(378)]
    public partial class Plugin : BasePlugin
    {
        // Define plugin properties
        public override string ModuleName => "GameModeManager";
        public override string ModuleVersion => "2.7.0";
        public override string ModuleAuthor => "Striker-Nick";
        public override string ModuleDescription => "A simple plugin to help administrators manage custom game modes, settings, and map rotations.";
        
        // Define class dependencies
        private readonly MenuFactory _menuFactory;
        private readonly GameModeApi _gameModeApi;
        private readonly VoteService _voteService;
        private readonly MapChooserBridge _mapChooser;
        private readonly AdminPanel _adminPanel;
        private readonly PanelAgent _panelAgent;
        private readonly StoreCredits _storeCredits;
        private readonly StoreLegs _storeLegs;
        private readonly RotationManager _rotationManager;
        private readonly PluginState _pluginState;
        private readonly PlayerFreeze _playerFreeze;
        private readonly WarmupManager _warmupManager;
        private readonly ServerManager _serverManager;
        private readonly TimeLimitManager _timeLimitManager;
        private readonly DependencyManager<Plugin, Config> _dependencyManager;

        // Define class constructor
        public Plugin(DependencyManager<Plugin, Config> dependencyManager, VoteService voteService, GameModeApi gameModeApi, MenuFactory menuFactory, MapChooserBridge mapChooser, AdminPanel adminPanel, PanelAgent panelAgent, StoreCredits storeCredits, StoreLegs storeLegs, RotationManager rotationManager, PluginState pluginState, WarmupManager warmupManager, ServerManager serverManager, TimeLimitManager timeLimitManager, PlayerFreeze playerFreeze)
        {
            _playerFreeze = playerFreeze;
            _timeLimitManager = timeLimitManager;
            _pluginState = pluginState;
            _warmupManager = warmupManager;
            _serverManager = serverManager;
            _rotationManager = rotationManager;
            _mapChooser = mapChooser;
            _adminPanel = adminPanel;
            _panelAgent = panelAgent;
            _storeCredits = storeCredits;
            _storeLegs = storeLegs;
            _menuFactory = menuFactory;
            _gameModeApi = gameModeApi;
            _voteService = voteService;
            _dependencyManager = dependencyManager;
        }

        // Define class properties
        public static Plugin? Instance;
        private readonly PluginCapability<IGameModeApi?> _gameCapability = new("game_mode:api");

        // Define on load behavior
        public override void Load(bool hotReload)
        {   
            // Define plugin instance
            Instance = this;

            // Load plugin dependencies
            _dependencyManager.OnPluginLoad(this);
            RegisterListener<OnMapStart>(_dependencyManager.OnMapStart);

            // Loaded while a map runs (css_plugins reload or load, or a new DLL copied in): no map start comes for it, so this
            // map's start runs now, with the mode the last load saved. At a server start there's no map yet, and it comes.
            string map = RunningMap();
            if (map.Length > 0)
                ResumeMap(map);
            else
                ReloadState.Delete(StateFile);

            // Load services
            PluginBinding.Withdraw(_gameCapability);
            Capabilities.RegisterPluginCapability(_gameCapability, () => _gameModeApi);
        }

        // Where an unload leaves the mode for the next load (ReloadState)
        private string StateFile => Path.Combine(ModuleDirectory, "data", "reload-state.json");

        // The map being played, or "" before the first map
        private static string RunningMap()
        {
            try
            {
                return Server.MapName ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        // The mode, the modes before it, the rotation count, RTV, the scheduled warmup and its MinPlayers and Ready, store agents'
        // legs, map rotation on or off, and the time limit, as the last load left them on this map. Without them (a first load
        // mid-map, or another map since) the config's default mode stands until the next change.
        private void ResumeMap(string map)
        {
            ReloadState? saved = ReloadState.Read(StateFile, Logger);
            ReloadState.Delete(StateFile);

            IMode? mode = saved != null && saved.AppliesTo(map, DateTime.UtcNow) ? saved.FindMode(_pluginState.Game.Modes) : null;
            if (saved != null && mode != null)
            {
                _pluginState.Game.CurrentMode = mode;
                _pluginState.Game.RecentModes = saved.RecentModes.ToList();
                _pluginState.Game.MapRotations = saved.MapRotations;
                _pluginState.Game.RtvInMode = saved.RtvInMode;
                // Not in a file from before 2.7.0: then every old round backup would count as this map's
                if (saved.MapStartedUtc != default)
                    _pluginState.MapStartedUtc = saved.MapStartedUtc;
                if (saved.WarmupScheduled)
                    _warmupManager.ScheduleWarmup(saved.WarmupMode);
                // Set by an admin, the panel or the mode's cfg, which doesn't run again: kept unless the config changed since
                if (saved.RotationsEnabled is { } rotations)
                    _pluginState.Game.RotationsEnabled = rotations.For(Config.Rotation.Enabled);
                if (saved.WarmupMinPlayers is { } minPlayers)
                    _pluginState.Game.WarmupMinPlayers = minPlayers.For(Config.Warmup.MinPlayers);
                if (saved.WarmupReady is { } ready)
                    _pluginState.Game.WarmupReady = ready.For(Config.Warmup.Ready);
                if (saved.WarmupReadyPercent is { } readyPercent)
                    _pluginState.Game.WarmupReadyPercent = readyPercent.For(Config.Warmup.ReadyPercent);
                if (saved.MapVoteAuto is { } autoVote)
                    _mapChooser.SetAutoVote(autoVote);
                if (saved.MapVoteExtend is { } extend)
                    _mapChooser.SetExtendInVote(extend);
                if (saved.StoreLegsHidden)
                    _storeLegs.Hide();
                Logger.LogInformation("Loaded on {Map}: the mode is still {Mode}.", map, mode.Name);
            }
            else
                Logger.LogWarning("Loaded on {Map} with no mode saved for it: the mode is {Mode}, the config's default, until the next mode change.", map, _pluginState.Game.CurrentMode.Name);

            // Every service's map start, but what only a real one needs (ModeManager's settings cfg and restart) is skipped
            _pluginState.ResumingMap = true;
            try
            {
                _dependencyManager.OnMapStart(map);
            }
            finally
            {
                _pluginState.ResumingMap = false;
            }

            // After the map start, which turns any time limit off
            if (saved?.TimeLimit != null && mode != null)
                _timeLimitManager.Resume(saved.TimeLimit);
        }

        // What the next load on this map needs to carry on. keepTimeLimit false: the unload ended GameModeManager's warmup, so the
        // match starts, which ends a time limit as it always does (TimeLimitManager's match start)
        private void SaveState(bool keepTimeLimit)
        {
            // With a config that was refused nothing loaded, and what the last load saved stays
            string map = RunningMap();
            if (map.Length == 0 || Config is null)
                return;

            new ReloadState
            {
                Map = map,
                SavedUtc = DateTime.UtcNow,
                MapStartedUtc = _pluginState.MapStartedUtc,
                Mode = _pluginState.Game.CurrentMode.Name,
                RecentModes = _pluginState.Game.RecentModes.ToList(),
                MapRotations = _pluginState.Game.MapRotations,
                RtvInMode = _pluginState.Game.RtvInMode,
                WarmupScheduled = _pluginState.Game.WarmupScheduled,
                WarmupMode = _warmupManager.RandomWarmup ? "Random" : _pluginState.Game.WarmupMode.Name,
                RotationsEnabled = new(_pluginState.Game.RotationsEnabled, Config.Rotation.Enabled),
                WarmupMinPlayers = new(_pluginState.Game.WarmupMinPlayers, Config.Warmup.MinPlayers),
                WarmupReady = new(_pluginState.Game.WarmupReady, Config.Warmup.Ready),
                WarmupReadyPercent = new(_pluginState.Game.WarmupReadyPercent, Config.Warmup.ReadyPercent),
                MapVoteAuto = _mapChooser.AutoVoteSet,
                MapVoteExtend = _mapChooser.ExtendSet,
                StoreLegsHidden = _storeLegs.Hidden,
                TimeLimit = keepTimeLimit ? _timeLimitManager.Save() : null,
            }.Save(StateFile, Logger);
        }

        // Define class methods
        public override void OnAllPluginsLoaded(bool hotReload)
        {
            base.OnAllPluginsLoaded(hotReload);
            LoadedPlugins.Refresh();

            // Check if PanoramaMenuManager is installed
            try
            {
                _menuFactory.Load();
                if (MenuFactory.Api is null)
                    Logger.LogError("PanoramaMenuManager (menu:nfcore) not found: GameModeManager menus are disabled. Install MenuManagerCore and shared/MenuManagerApi.");
                _menuFactory.LoadMenus();
            }
            catch (Exception ex)
            {
                Logger.LogError("PanoramaMenuManager could not be loaded (is shared/MenuManagerApi/MenuManagerApi.dll installed?)");
                Logger.LogError(ex.Message);
            }

            // What GameModeManager uses inside CounterStrikeSharp and other plugins, checked now: a member an update changed is
            // logged once and turns off only what needs it (Common/PluginBinding.cs). GG1MapChooser's, its vote panel's and
            // CS2-SimpleAdmin's are checked as they start below; a plugin loaded later, when it's first used.
            CssInternals.Check(Logger);
            StoreLink.Check();
            VipCoreLink.Check();
            MatchZyMatch.Check();

            // GG1MapChooser: write the mode pools and select the current mode's pool
            _mapChooser.Initialize();

            // CS2-SimpleAdmin: add the Game Modes section to its admin menu
            _adminPanel.Initialize();
            return;
        }

        public override void Unload(bool hotReload)
        {
            // Other plugins find no API until the next load, instead of this copy for good
            PluginBinding.Withdraw(_gameCapability);
            // Close a running vote (its panel / menus) before the plugin goes away
            _voteService.Cancel();
            // A running warmup's settings go back, the mode's plugins with them, and the game's warmup ends: the next load knows
            // of no warmup to end, and its timer would run on (held, with a ready-up)
            bool warmupEnds = _pluginState.Game.WarmupRunning;
            _warmupManager.EndWarmup(WarmupEnd.Unload);
            // The unload stops the hold's timers: players held for a change that won't come now are let go
            _serverManager.Unload();
            _playerFreeze.Unload();
            // The mode and rotation, for the next load on this map
            SaveState(keepTimeLimit: !warmupEnds);
            // GG1MapChooser's own vote options back: this mode's would stay in it for good
            _mapChooser.Unload();
            _adminPanel.Unload();
            // The web panel's link closes, so a reload doesn't leave an old one running
            _panelAgent.Stop();
            _storeCredits.Unload();
            _storeLegs.Reset();
            // Hibernation back on, if the empty server rotation turned it off
            _rotationManager.Unload();
            base.Unload(hotReload);
        }
    }
}