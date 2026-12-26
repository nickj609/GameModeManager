// Included libraries
using MenuManager;
using System.Runtime.CompilerServices;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;
using Microsoft.Extensions.Localization;
using CounterStrikeSharp.API.Modules.Timers;

// Declare namespace
namespace GameModeManager.Integrations.SimpleAdmin
{
    // Define class
    // Optional: when CS2-SimpleAdmin is installed, its main menu gets a "Manage game" section with Maps, Modes, Settings,
    // Warmup and Rotation. Uses SimpleAdmin's public API (capability simpleadmin:api) through SimpleAdminLink, which checks
    // each member it needs once, and its own menus, so Back works and they match its panel. Without SimpleAdmin, or when an
    // update changed a member the section needs (logged once), nothing here runs, and the chat commands work the same.
    // The actions are the same methods those menus call, so only the display is separate.
    public partial class AdminPanel : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private MapMenus _mapMenus;
        private ModeMenus _modeMenus;
        private PlayerMenu _playerMenu;
        private MapChooserBridge _mapChooser;
        private PluginState _pluginState;
        private SettingMenus _settingMenus;
        private SettingStates _settingStates;
        private ActionMenus _actionMenus;
        private MatchZyMenus _matchZyMenus;
        private RotationManager _rotationManager;
        private StringLocalizer _localizer;
        private Config _config = new Config();
        private ILogger<AdminPanel> _logger;
        private IStringLocalizer _iLocalizer;

        // Define class constructor
        public AdminPanel(PluginState pluginState, MapMenus mapMenus, ModeMenus modeMenus, PlayerMenu playerMenu, MapChooserBridge mapChooser, SettingMenus settingMenus, SettingStates settingStates, ActionMenus actionMenus, MatchZyMenus matchZyMenus, RotationManager rotationManager, StringLocalizer localizer, IStringLocalizer iLocalizer, ILogger<AdminPanel> logger)
        {
            _matchZyMenus = matchZyMenus;
            _rotationManager = rotationManager;
            _logger = logger;
            _mapMenus = mapMenus;
            _modeMenus = modeMenus;
            _playerMenu = playerMenu;
            _mapChooser = mapChooser;
            _localizer = localizer;
            _iLocalizer = iLocalizer;
            _pluginState = pluginState;
            _settingMenus = settingMenus;
            _settingStates = settingStates;
            _actionMenus = actionMenus;
        }

        // Define class properties
        // PMM_SimpleAdmin draws what comes after this on the right of the row, as a hint: a dot between thin spaces (U+2009),
        // like its own. CS2-SimpleAdmin's plain menus show it as "Name · value".
        private const string HintSeparator = " · ";
        private PluginBinding? _members;
        private object? _api;
        private object? _failedApi;
        public bool Active => _api != null;
        private Action? _readyHandler;
        private readonly ConditionalWeakTable<object, string> _titles = new(); // Each page's title, for PMM_SimpleAdmin's arrows
        private const string Category = "gamemodemanager";
        private const string SectionPermission = "@css/generic"; // Each row has its own, so an admin with only one still gets in
        private const string ModePermission = "@css/changemap"; // Same flags as the commands behind these menus
        private const string CvarPermission = "@css/cvar";
        private readonly List<string> _entries = new();

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;
        }

        // Define class methods
        // After all plugins loaded. SimpleAdmin can also load later (its database wasn't set up yet) or be replaced by a new
        // copy, so it's looked for again.
        public void Initialize()
        {
            if (!_config.AdminPanel.Enabled)
                return;

            Attach();
            _plugin?.AddTimer(10.0f, Attach, TimerFlags.REPEAT);
        }

        // SimpleAdmin fires its ready event when its data is loaded, also after a reload of it
        private void Attach()
        {
            // Checked now, so a changed member is logged at load: PMM_SimpleAdmin's for the arrows too
            _members = SimpleAdminLink.Members();
            SimpleAdminArrows.Members();
            if (_members == null || !_members.On(SimpleAdminMembers.Section))
                return;

            object? api;
            try
            {
                api = SimpleAdminLink.Api(_members);
            }
            catch (Exception)
            {
                return; // Still loading, or on its way out: looked for again
            }
            if (api == null || ReferenceEquals(api, _api) || ReferenceEquals(api, _failedApi))
                return;

            try
            {
                Detach(); // From the copy it replaces
                _api = api;
                _readyHandler = () => Server.NextFrame(Register);
                _members.Event(SimpleAdminMembers.Ready).AddEventHandler(_api, _readyHandler);
                Register();

                // Questions about a setting changed in this panel (restart now? turn on sv_cheats?) are asked here too
                _settingMenus.AdminPanelQuestion = OpenQuestionPage;

                // The MatchZy entry comes and goes with MatchZy
                WatchMatchZy();
            }
            catch (Exception ex)
            {
                _failedApi = api; // Said once: not tried again with this copy
                _api = null;
                _logger.LogWarning("CS2-SimpleAdmin section not added: {Message}", (ex.InnerException ?? ex).Message);
            }
        }

        public void Unload() => Detach();

        private void Detach()
        {
            if (_api == null)
                return;

            try
            {
                if (_readyHandler != null)
                    _members!.Event(SimpleAdminMembers.Ready).RemoveEventHandler(_api, _readyHandler);
                Unregister();
            }
            catch
            {
                // SimpleAdmin is already gone
            }
            _api = null;
        }

        private void Register()
        {
            if (_api == null)
                return;

            Unregister();

            // Registering the section again starts it empty, so the rows always keep this order
            Call(SimpleAdminMembers.RegisterCategory, Category, "admin.manage-game", SectionPermission, _iLocalizer);
            if (_config.Commands.Maps)
            {
                AddEntry("maps", "admin.maps", ModePermission, MapsMenu);
                Call(SimpleAdminMembers.UnregisterMenu, "server", "changemap"); // SimpleAdmin's own list ignores the current mode
            }
            if (_config.Commands.Mode)
                AddEntry("modes", "admin.modes", ModePermission, ModesMenu);
            if (_config.Settings.Enabled)
                AddEntry("settings", "admin.game-settings", CvarPermission, SettingsMenu);
            // Not while MatchZy is loaded: it runs its own warmup and ready-up (its Match controls start the match)
            if (_config.Warmup.Enabled && !MatchZyMatch.Loaded)
                AddEntry("warmup", "admin.warmup", CvarPermission, WarmupMenu);
            if (_config.Actions.Enabled && (_pluginState.Game.Actions.Count > 0 || _config.Actions.Rounds))
                AddEntry("actions", "admin.actions", SectionPermission, p => ActionsMenu(p, null)); // Each action has its own flag
            AddEntry("rotation", "admin.rotation", CvarPermission, RotationMenu);
            _matchZyShown = MatchZyMatch.Loaded;
            if (_matchZyShown)
                AddEntry("matchzy", "matchzy.title", MatchZyMatch.Permission, MatchZyMenu);
            _logger.LogInformation("Added Manage game to CS2-SimpleAdmin's menu");
        }

        // The page !maps, !modes, !settings or !warmup opens when AdminPanel.CommandMenus is "admin". False when SimpleAdmin or
        // that page isn't loaded, so the command opens GameModeManager's own menu instead.
        public bool Open(CCSPlayerController player, string page)
        {
            if (_api == null || !_entries.Contains(page) || !_config.AdminPanel.CommandMenus.Equals("admin", StringComparison.OrdinalIgnoreCase))
                return false;

            Func<CCSPlayerController, object>? factory = page switch
            {
                "maps" => MapsMenu,
                "modes" => ModesMenu,
                "settings" => SettingsMenu,
                "warmup" => WarmupMenu,
                "actions" => p => ActionsMenu(p, null),
                "matchzy" => MatchZyMenu,
                _ => null
            };
            if (factory == null)
                return false;

            try
            {
                OpenMenu(InLanguage(factory)(player), player);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("CS2-SimpleAdmin's {Page} page didn't open, so the default menu opens: {Message}", page, (ex.InnerException ?? ex).Message);
                return false;
            }
        }

        private void Unregister()
        {
            foreach (string id in _entries)
                Call(SimpleAdminMembers.UnregisterMenu, Category, id);
            _entries.Clear();
        }

        // Func<player, MenuContext, object> bound to Factory.Invoke(player, object). The name's key goes through _iLocalizer.
        private void AddEntry(string id, string nameKey, string permission, Func<CCSPlayerController, object> factory)
        {
            Type factoryType = _members!.Method(SimpleAdminMembers.RegisterMenu).GetParameters()[3].ParameterType;
            var menuFactory = Delegate.CreateDelegate(factoryType, new Factory(InLanguage(factory)), typeof(Factory).GetMethod(nameof(Factory.Invoke))!);
            Call(SimpleAdminMembers.RegisterMenu, Category, id, nameKey, menuFactory, permission, null, _iLocalizer);
            _entries.Add(id);
        }

        // One of SimpleAdmin's API members, checked by SimpleAdminLink when the section was added
        private object? Call(PluginMember member, params object?[] arguments)
        {
            return _members!.Call(member, _api, arguments);
        }

        private object NewMenu(string title, CCSPlayerController player)
        {
            object menu = Call(SimpleAdminMembers.CreateMenu, title, Category, player)!;
            _titles.AddOrUpdate(menu, title);
            return menu;
        }

        private void AddOption(object menu, string name, Action<CCSPlayerController> action, bool disabled = false)
        {
            Call(SimpleAdminMembers.AddOption, menu, name, action, disabled, null);
        }

        private void AddSubMenu(object menu, string name, Func<CCSPlayerController, object> factory, bool disabled = false)
        {
            Call(SimpleAdminMembers.AddSubMenu, menu, name, InLanguage(factory), disabled, null);

            // PMM_SimpleAdmin's panel shows its "›" from the start, instead of after the first click. The page's title is the
            // one GameModeManager gave it: SimpleAdmin's MenuBuilder shows it as it is.
            if (!disabled && _titles.TryGetValue(menu, out string? title))
                SimpleAdminArrows.Learn(title, name);
        }

        private void OpenMenu(object menu, CCSPlayerController player)
        {
            Call(SimpleAdminMembers.OpenMenu, menu, player);
        }

        private void LogCommand(CCSPlayerController player, string command)
        {
            Call(SimpleAdminMembers.LogCommand, player, command);
        }

        // These pages are built when they open, so each is built in the player's language. The section's name and its rows
        // are localized by SimpleAdmin, like its own menus.
        private static Func<CCSPlayerController, object> InLanguage(Func<CCSPlayerController, object> factory)
        {
            return player =>
            {
                using (MenuLanguages.For(player))
                    return factory(player);
            };
        }

        // Closes the menu, runs the action and records it in SimpleAdmin's log
        private void Act(CCSPlayerController player, string logged, Action action)
        {
            MenuFactory.Api?.CloseMenu(player);
            action();
            LogCommand(player, logged);
        }

        // For css_gmm_status
        public string Status()
        {
            if (!_config.AdminPanel.Enabled)
                return "turned off";
            if (_members == null)
                return "not added, CS2-SimpleAdmin isn't installed";
            if (!_members.On(SimpleAdminMembers.Section))
                return $"not added, CS2-SimpleAdmin {_members.Status()}";
            return _api != null ? $"added, CS2-SimpleAdmin {_members.Version}" : "not added, CS2-SimpleAdmin's API isn't loaded";
        }

        // Define child class
        private sealed class Factory
        {
            private readonly Func<CCSPlayerController, object> _factory;

            public Factory(Func<CCSPlayerController, object> factory) => _factory = factory;

            public object Invoke(CCSPlayerController player, object context) => _factory(player);
        }
    }
}
