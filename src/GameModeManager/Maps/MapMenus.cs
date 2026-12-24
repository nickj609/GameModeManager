// Included libraries
using MenuManager;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Menu;

// Declare namespace
namespace GameModeManager.Maps
{
    // Define class
    public class MapMenus : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private PluginState _pluginState;
        private StringLocalizer _localizer;
        private ServerManager _serverManager;
        private MapChooserBridge _mapChooser;
        private VoteService _voteService;
        private MenuLanguages _languages;

        private NextMapAnnouncer _nextMapAnnouncer;

        // Define class constructor
        public MapMenus(PluginState pluginState, StringLocalizer localizer, ServerManager serverManager, MapChooserBridge mapChooser, VoteService voteService, MenuLanguages languages, NextMapAnnouncer nextMapAnnouncer)
        {
            _nextMapAnnouncer = nextMapAnnouncer;
            _languages = languages;
            _localizer = localizer;
            _mapChooser = mapChooser;
            _voteService = voteService;
            _pluginState = pluginState;
            _serverManager = serverManager;
        }

        // Define class properties
        public LocalizedMenu MainMenu = new(); // Admin menu (!maps)
        public LocalizedMenu VoteMenu = new(); // Player menu (!game, !changemap): no Back or random vote, which are for admins

        // Define on map start behavior
        // Built again for each map, so the current map and mode are the ones greyed out. A frame later: the current map is set by then.
        public void OnMapStart(string map)
        {
            Server.NextFrame(() =>
            {
                if (MenuFactory.Api != null)
                    Load();
            });
        }

        // Define load method
        // Built once per mode, in each language: ModeCommands calls this again when the mode changes
        public void Load()
        {
            LocalizedMenu _main = new();
            LocalizedMenu _vote = new();
            _languages.ForEach(culture =>
            {
                _vote.Set(culture, CreateVoteMenu(null, null));
                _main.Set(culture, CreateMainMenu());
            });
            MainMenu = _main;
            VoteMenu = _vote;
        }

        private IMenu? CreateMainMenu()
        {
            IMenu? listMenu = MenuFactory.Api?.GetMenu(_localizer.Localize("admin.change-map"), player => MainMenu.Open(player));

            foreach (IMap _map in _pluginState.Game.CurrentMode.MapSet)
            {
                MenuActions.Add(listMenu, _map.DisplayName, (player, option) =>
                {
                    MenuFactory.Api?.CloseMenu(player);
                    ChangeMap(player, _map);
                }, _pluginState.Game.IsCurrentMap(_map));   // The current map is greyed out
            }

            // GG1's next map: it changes at the end of the match
            IMenu? nextMenu = MenuFactory.Api?.GetMenu(_localizer.Localize("commands.menu-nextmap"), player => MainMenu.Open(player));
            foreach (IMap _map in _pluginState.Game.CurrentMode.MapSet)
            {
                MenuActions.Add(nextMenu, _map.DisplayName, (player, option) =>
                {
                    MenuFactory.Api?.CloseMenu(player);
                    SetNextMap(player, _map);
                }, _pluginState.Game.IsCurrentMap(_map));   // The current map is greyed out
            }

            IMenu? voteMenu = CreateVoteMenu(player => MainMenu.Open(player), StartVote);

            IMenu? mainMenu = MenuFactory.Api?.GetMenu(_localizer.Localize("admin.maps"));
            mainMenu?.AddMenuOption(_localizer.Localize("admin.change-map"), (player, option) => listMenu?.Open(player));
            mainMenu?.AddMenuOption(_localizer.Localize("admin.next-map"), (player, option) => nextMenu?.Open(player));
            mainMenu?.AddMenuOption(_localizer.Localize("admin.start-vote"), (player, option) => voteMenu?.Open(player));
            return mainMenu;
        }

        // A yes/no vote on one map, with a random vote on top for admins
        private IMenu? CreateVoteMenu(Action<CCSPlayerController>? back, Action<CCSPlayerController>? randomVote)
        {
            IMenu? menu = MenuFactory.Api?.GetMenu(back != null ? _localizer.Localize("admin.start-vote") : _localizer.Localize("admin.start-vote"), back);
            if (randomVote != null)
            {
                MenuActions.Add(menu, _localizer.Localize("admin.random-vote"), (player, option) =>
                {
                    MenuFactory.Api?.CloseMenu(player);
                    randomVote(player);
                });
            }
            foreach (IMap _map in _pluginState.Game.CurrentMode.MapSet)
            {
                MenuActions.Add(menu, _map.DisplayName, (player, option) =>
                {
                    MenuFactory.Api?.CloseMenu(player);
                    StartVote(player, _map);
                }, _pluginState.Game.IsCurrentMap(_map));   // The current map is greyed out
            }
            return menu;
        }

        // Define class methods
        // Each takes a player (a menu, a command) or a Caller, which is how the web panel asks: the same messages, with the
        // admin's name, and the reply goes back to the panel instead of a player
        public void ChangeMap(CCSPlayerController player, IMap map) => ChangeMap(Caller.Of(player), map);

        public void ChangeMap(Caller caller, IMap map)
        {
            // Refused while the map already changes, before anyone is told it changes
            if (_serverManager.MapChanging)
            {
                PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Warning, "general.validation.map-changing");
                return;
            }
            Server.PrintToChatAll(_localizer.LocalizeWithPrefix("changemap.message", caller.Name, map.DisplayName));
            PlayerFeedback.Notify(caller, _localizer, "notify.map", MenuNotice.Success, "admin.done.changemap", map.DisplayName);
            _serverManager.ChangeMapInPool(map);
        }

        public void StartVote(CCSPlayerController player, IMap map) => StartVote(Caller.Of(player), map);

        public void StartVote(Caller caller, IMap map)
        {
            if (_pluginState.Game.IsCurrentMap(map))
            {
                PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Warning, "general.validation.current");
                return;
            }
            _voteService.StartYesNo(caller, () => _localizer.Localize("map.vote.menu-title", map.DisplayName), () => _serverManager.ChangeMapInPool(map), map.DisplayName);
        }

        // GameModeManager announces the next map or mode to everyone, so an admin who sets it needs no reply of their own
        public bool AnnouncesNext => _nextMapAnnouncer.Announces();

        public void SetNextMap(CCSPlayerController player, IMap map) => SetNextMap(Caller.Of(player), map);

        public void SetNextMap(Caller caller, IMap map)
        {
            if (_pluginState.Game.IsCurrentMap(map))
                PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Warning, "general.validation.current");
            else if (!_mapChooser.SetNextMap(map))
                PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Warning, "admin.vote-unavailable");
            else
                if (!_nextMapAnnouncer.Announces())   // The announcement to everyone tells the admin too
                    PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Success, "admin.done.nextmap", map.DisplayName);
        }

        private bool OnlyOneMap(Caller caller)
        {
            if (_pluginState.Game.CurrentMode.MapSet.Count >= 2)
                return false;

            PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Warning, "admin.one-map");
            return true;
        }

        // A random vote started by a player follows the vote rules (cooldown, minimum players, warmup)
        public void StartPlayerVote(CCSPlayerController player)
        {
            if (OnlyOneMap(Caller.Of(player)))
                return;

            if (_voteService.TryStartExternal(player))
                StartVote(player);
        }

        // GG1MapChooser's vote across several maps
        public void StartVote(CCSPlayerController player) => StartVote(Caller.Of(player));

        public void StartVote(Caller caller)
        {
            if (OnlyOneMap(caller))
                return;

            if (!_mapChooser.StartMapVote())
                PlayerFeedback.Send(caller, _localizer, "notify.map", MenuNotice.Warning, "admin.vote-unavailable");
        }
    }
}
