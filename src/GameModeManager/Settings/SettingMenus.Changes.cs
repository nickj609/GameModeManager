// Included libraries
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using MenuManager;
using GameModeManager.Shared.Models;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Timers;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

// Declare namespace
namespace GameModeManager.Settings
{
    // Define class
    // Turning settings on and off, setting values, votes on them, and the same for other plugins (game_mode:api)
    public partial class SettingMenus
    {
        // Define class methods
        // A setting can only be turned on or off when it has that cfg file
        public static bool CanChange(ISetting setting, bool enable)
        {
            return (enable ? setting.Enable : setting.Disable) != "";
        }

        // The flag a setting's header asks for, else the one !settings needs
        public static string PermissionOf(ISetting setting)
        {
            return setting is Setting { Permission.Length: > 0 } own ? own.Permission : DefaultPermission;
        }

        // A setting that clashes with a loaded plugin ("// conflicts: MatchZy") isn't in the menus: that plugin has its own
        public static bool Hidden(ISetting setting) => setting is Setting own && (LoadedPlugins.AnyLoaded(own.Conflicts) || !LoadedPlugins.AllLoaded(own.Requires));
        public static bool Hidden(ValueSetting setting) => LoadedPlugins.AnyLoaded(setting.Conflicts) || !LoadedPlugins.AllLoaded(setting.Requires);

        public static bool InVotesOf(ISetting setting)
        {
            return setting is not Setting own || own.InVotes;
        }

        public static bool Allowed(CCSPlayerController player, string permission)
        {
            return AdminManager.PlayerHasPermissions(player, permission.Length > 0 ? permission : DefaultPermission);
        }

        // Turns a setting on or off. One that applies after a restart, or from the next round, asks about it when the admin closes
        // the menu (AfterChange), so the caller can open its page again straight away
        public void ChangeSetting(CCSPlayerController player, ISetting setting, bool enable, bool fromAdminPanel = false)
        {
            PlayerFeedback.ChatAll(_localizer, enable ? "enable.changesetting.message" : "disable.changesetting.message", player.PlayerName, setting.DisplayName);
            PlayerFeedback.Notify(player, _localizer, "notify.setting", MenuNotice.Success, enable ? "admin.done.setting-enabled" : "admin.done.setting-disabled", setting.DisplayName);
            _states.Expect(setting, enable);
            RunFile(setting.Name, enable ? setting.Enable : setting.Disable);
            _events.RaiseSettingChanged(setting, enable);
            AfterChange(player, setting.DisplayName, AppliesOf(setting), fromAdminPanel);
        }

        public void StartVote(CCSPlayerController player, ISetting setting, bool enable)
        {
            SettingApplies applies = AppliesOf(setting);
            string key = (enable ? "vote.enable-setting" : "vote.disable-setting") + (applies == SettingApplies.Restart ? "-restart" : "");
            _voteService.StartYesNo(player, () => _localizer.Localize(key, setting.DisplayName), () =>
            {
                RunFile(setting.Name, enable ? setting.Enable : setting.Disable);
                _events.RaiseSettingChanged(setting, enable);
                AfterVote(setting.DisplayName, applies);
            });
        }

        public void SetValue(CCSPlayerController player, ValueSetting setting, int index, bool fromAdminPanel = false)
        {
            string label = setting.Values[index].Label;
            PlayerFeedback.ChatAll(_localizer, "setvalue.changesetting.message", player.PlayerName, setting.Name, label);
            PlayerFeedback.Notify(player, _localizer, "notify.setting", MenuNotice.Success, "admin.done.setting-set", setting.Name, label);
            _states.ExpectValue(setting, index);
            RunFile(setting.Name, setting.Values[index].File);
            _events.RaiseValueSettingChanged(setting, label);
            AfterChange(player, setting.Name, setting.Applies, fromAdminPanel);
        }

        public void StartValueVote(CCSPlayerController player, ValueSetting setting, int index)
        {
            string key = "vote.set-setting" + (setting.Applies == SettingApplies.Restart ? "-restart" : "");
            _voteService.StartYesNo(player, () => _localizer.Localize(key, setting.Name, setting.Values[index].Label), () =>
            {
                RunFile(setting.Name, setting.Values[index].File);
                _events.RaiseValueSettingChanged(setting, setting.Values[index].Label);
                AfterVote(setting.Name, setting.Applies);
            });
        }

        // Define sv_cheats methods
        public bool TurnsOnCheats(ISetting setting) => _states.TurnsOnCheats(setting);
        public bool TurnsOnCheats(ValueSetting setting, int index) => _states.TurnsOnCheats(setting, index);

        // Players can vote on it: its header allows it, and it doesn't leave sv_cheats on (that's for an admin to decide)
        public bool Votable(ISetting setting)
        {
            return InVotesOf(setting) && !_states.TurnsOnCheats(setting);
        }

        public bool Votable(ValueSetting setting)
        {
            return setting.InVotes && !_states.TurnsOnCheats(setting);
        }

        // A change that leaves sv_cheats on asks first, in the menu it came from, and says what it means: every player can
        // use cheat commands. Yes applies it; No goes back. Without needed, it just applies.
        public void ConfirmCheats(CCSPlayerController player, string name, bool needed, Action apply, Action<CCSPlayerController>? back, bool fromAdminPanel = false)
        {
            if (!needed)
            {
                apply();
                return;
            }

            PlayerFeedback.Notify(player, _localizer, "notify.setting", MenuNotice.Warning, "setting.cheats-warning", name);
            Action no = () =>
            {
                if (back != null)
                    back(player);
                else
                    MenuFactory.Api?.CloseMenu(player);
            };

            using var _culture = MenuLanguages.For(player);
            string title = _localizer.Localize("setting.cheats-title");
            string yes = _localizer.Localize("setting.cheats-yes");
            string cancel = _localizer.Localize("setting.cheats-no");
            if (fromAdminPanel && AdminPanelQuestion?.Invoke(player, title, new List<(string, Action)> { (yes, apply), (cancel, no) }) == true)
                return;

            IMenu? menu = MenuFactory.Api?.GetMenu(title, back);
            if (menu == null)
                return;
            MenuActions.Add(menu, yes, (p, option) =>
            {
                MenuFactory.Api?.CloseMenu(p);
                apply();
            });
            MenuActions.Add(menu, cancel, (p, option) => no());
            menu.Open(player);
        }

        // Runs a setting's file and remembers it for this map. Ending a warmup puts the values from before it back
        // (WarmupSnapshot) and runs the mode's cfg again. Both can undo a setting (bots.cfg sets bot_difficulty, for one), so the
        // changes made on this map are run again after that.
        private void RunFile(string setting, string file)
        {
            Run(file);
            _changedThisMap.RemoveAll(change => change.Setting.Equals(setting, StringComparison.OrdinalIgnoreCase));
            _changedThisMap.Add((setting, file));
        }

        private void OnWarmupEnded()
        {
            foreach ((string _, string file) in _changedThisMap)
                Run(file);
        }

        private void Run(string file)
        {
            string cfg = $"{_config.Settings.Folder}/{file}";
            RoundStartHook.Changed(cfg);
            Server.ExecuteCommand($"exec {cfg}");
        }

        // Define API methods
        // A change from another plugin (game_mode:api): no admin to name or ask, so players are only told when it applies.
        // One that needs a restart waits for the plugin to restart the match. A setting hidden from the menus can't be changed:
        // the plugin it conflicts with is loaded, or one it needs isn't.
        public bool ApplyFromApi(ISetting setting, bool enable)
        {
            if (!CanChange(setting, enable) || Hidden(setting))
                return false;

            _states.Expect(setting, enable);
            RunFile(setting.Name, enable ? setting.Enable : setting.Disable);
            _events.RaiseSettingChanged(setting, enable);
            AnnounceApplies(setting.DisplayName, AppliesOf(setting));
            return true;
        }

        public bool ApplyValueFromApi(ValueSetting setting, string label)
        {
            int index = setting.Values.FindIndex(value => value.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
            if (index < 0 || Hidden(setting))
                return false;

            _states.ExpectValue(setting, index);
            RunFile(setting.Name, setting.Values[index].File);
            _events.RaiseValueSettingChanged(setting, setting.Values[index].Label);
            AnnounceApplies(setting.Name, setting.Applies);
            return true;
        }

        // From the web panel: announced with the admin's name like a change from the admin menu. Returns when it applies, so the
        // panel can ask what the menus ask ("Changes need a match restart", "Changes apply next round") and send the answer.
        public SettingApplies ChangeFromPanel(Caller caller, ISetting setting, bool enable)
        {
            PlayerFeedback.ChatAll(_localizer, enable ? "enable.changesetting.message" : "disable.changesetting.message", caller.Name, setting.DisplayName);
            PlayerFeedback.Notify(caller, _localizer, "notify.setting", MenuNotice.Success, enable ? "admin.done.setting-enabled" : "admin.done.setting-disabled", setting.DisplayName);
            _states.Expect(setting, enable);
            RunFile(setting.Name, enable ? setting.Enable : setting.Disable);
            _events.RaiseSettingChanged(setting, enable);
            return AfterPanelChange(setting.DisplayName, AppliesOf(setting));
        }

        public SettingApplies SetValueFromPanel(Caller caller, ValueSetting setting, int index)
        {
            string label = setting.Values[index].Label;
            PlayerFeedback.ChatAll(_localizer, "setvalue.changesetting.message", caller.Name, setting.Name, label);
            PlayerFeedback.Notify(caller, _localizer, "notify.setting", MenuNotice.Success, "admin.done.setting-set", setting.Name, label);
            _states.ExpectValue(setting, index);
            RunFile(setting.Name, setting.Values[index].File);
            _events.RaiseValueSettingChanged(setting, label);
            return AfterPanelChange(setting.Name, setting.Applies);
        }

        // The panel's answer to "Restart now": the same chat line as the menus' (names = the changed settings)
        public void RestartFromPanel(string admin, string names)
        {
            PlayerFeedback.ChatAll(_localizer, "restart.message", admin, names);
            Server.ExecuteCommand("mp_restartgame 1");
        }

        // The panel's answer to "End round". False when the round couldn't be ended (the changes apply next round anyway).
        public bool EndRoundFromPanel(string admin, string names)
        {
            if (!_gameRules.EndRoundAsDraw())
                return false;
            PlayerFeedback.ChatAll(_localizer, "setting.round-ended", admin, names);
            return true;
        }

        // Like AfterChange, without the question: the panel asks it
        private SettingApplies AfterPanelChange(string name, SettingApplies applies)
        {
            if (applies == SettingApplies.Now)
                return applies;
            Pending(applies, name);
            if (applies == SettingApplies.NextRound)
                PlayerFeedback.ChatAll(_localizer, "setting.applies-round", name);
            else if (applies == SettingApplies.MapChange)
                PlayerFeedback.ChatAll(_localizer, "setting.applies-map", name);
            return applies;
        }

        private void AnnounceApplies(string name, SettingApplies applies)
        {
            if (applies == SettingApplies.Now)
                return;

            Pending(applies, name);
            string key = applies switch
            {
                SettingApplies.NextRound => "setting.applies-round",
                SettingApplies.MapChange => "setting.applies-map",
                _ => "setting.applies-restart"
            };
            PlayerFeedback.ChatAll(_localizer, key, name);
        }
    }
}
