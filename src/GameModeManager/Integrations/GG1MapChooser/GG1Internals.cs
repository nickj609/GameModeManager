// Included libraries
using System.Collections;
using System.Reflection;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // Everything that reaches inside GG1MapChooser, so an update that changes it only affects this class. Its public API
    // comes through GG1Api. Its other members (GG1Members) are looked up once, when GG1's code is first found, and checked:
    // one that's missing or changed is logged once and turns off only the features that need it. MapChooserBridge makes the
    // decisions; PmmGG1Internals reaches the vote panel bridge.
    public class GG1Internals : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private ILogger<GG1Internals> _logger;

        // Define class constructor
        public GG1Internals(ILogger<GG1Internals> logger)
        {
            _logger = logger;
        }

        // Define class properties
        // GG1's API object and plugin as last found. The lookup is cheap and made on each use, so a GG1 that loads after
        // GameModeManager, or is reloaded, is picked up straight away.
        private object? _api;
        private BasePlugin? _mapChooser;
        private bool _apiMissing;           // ggmcAPI.dll can't be loaded: not tried again until the next map
        private bool _apiMissingLogged;
        private bool _voteGuardBroken;      // This ggmcAPI has no GGMC_IsVoteInProgress
        private PluginBinding? _binding;    // GG1's members in its loaded code, kept until a reload brings new code

        // GG1 was found, or its new copy after a reload: what GameModeManager set in it is set again
        public event Action? Found;

        public bool Available => FindApi() != null;

        // GG1's members as found, for css_gmm_status and the web panel. Null when GG1 isn't loaded.
        public PluginBinding? Members => FindApi() != null ? _binding : null;

        // GG1's plugin folder. Not its assembly's Location: CounterStrikeSharp loads plugins for hot reload, from memory, so
        // that's empty. Its usual folder when GG1's plugin can't be read.
        public string? ModuleDirectory => FindMapChooser()?.ModuleDirectory ?? (Available ? Path.Combine(PluginDatabase.CssRoot, "plugins", "GG1MapChooser") : null);

        // Define on map start behavior
        public void OnMapStart(string mapName)
        {
            _apiMissing = false;
        }

        // Define class methods
        // GG1's public API object (capability ggmc:api). Its members are checked the first time each copy of GG1 is found.
        private object? FindApi()
        {
            if (_apiMissing)
                return null;

            object? api = null;
            try
            {
                // It never takes its API back: unloaded, its last copy would still answer, a vote it was in for good
                api = LoadedPlugins.IsUnloaded(GG1Members.Contract.Plugin) ? null : GG1Api.Find();
            }
            catch (Exception ex) when (GG1Api.MissingApi(ex))
            {
                _apiMissing = true;
                if (!_apiMissingLogged)
                    _logger.LogWarning("GG1MapChooser's API (shared/ggmcAPI/ggmcAPI.dll) can't be loaded: {Message}", ex.Message);
                _apiMissingLogged = true;
            }

            if (ReferenceEquals(api, _api))
                return _api;

            _api = api;
            _mapChooser = null;
            if (_api != null && _binding?.Assembly != _api.GetType().Assembly)
            {
                _binding = PluginBinding.For(GG1Members.Contract, _api.GetType().Assembly);
                _binding.Log(_logger);
            }
            if (_api != null)
                Found?.Invoke();
            return _api;
        }

        // The GG1MapChooser plugin instance (held by its API object)
        private BasePlugin? FindMapChooser()
        {
            if (_mapChooser != null)
                return _mapChooser;

            object? api = FindApi();
            if (api != null && _binding?.Has(GG1Members.MapChooser) == true)
                _mapChooser = _binding.Read(GG1Members.MapChooser, api) as BasePlugin;
            return _mapChooser;
        }

        // GG1's plugin and its members, when everything this feature needs was found. Null otherwise: the binding said why
        // when GG1 was found.
        private (BasePlugin Plugin, PluginBinding Members)? Use(PluginFeature feature)
        {
            BasePlugin? plugin = FindMapChooser();
            return plugin != null && _binding!.On(feature) ? (plugin, _binding) : null;
        }

        public bool VoteInProgress()
        {
            object? api = FindApi();
            if (api == null || _voteGuardBroken)
                return false;

            try
            {
                return GG1Api.VoteInProgress(api);
            }
            catch (Exception ex) when (GG1Api.MissingApi(ex))
            {
                _voteGuardBroken = true;
                _logger.LogWarning("GG1MapChooser's API has no GGMC_IsVoteInProgress ({Message}), so GameModeManager doesn't wait for its votes. Update GameModeManager, or use the GG1MapChooser version it was made for.", ex.Message);
                return false;
            }
        }

        // GG1 keeps the vote's result in _roundEndMap until it changes the map
        public bool NextMapChosen()
        {
            return NextMap() != null;
        }

        // The map or mode entry GG1 changes to next, or null when there's none yet (or it can't be read)
        public string? NextMap()
        {
            if (Use(GG1Members.NextMap) is not { } gg1)
                return null;
            return gg1.Members.Read(GG1Members.RoundEndMap, gg1.Plugin) is string { Length: > 0 } map ? map : null;
        }

        // GG1's flag for a map change it has started. Null when it can't be read: callers then don't wait for GG1.
        public bool? MapChanging()
        {
            if (Use(GG1Members.MapChange) is not { } gg1)
                return null;
            return gg1.Members.Read(GG1Members.MapIsChanging, gg1.Plugin) as bool?;
        }

        // GG1 takes its flag back only at the next map start. After a change that failed (a workshop map that's gone) it would
        // refuse every other change, next map and vote until then.
        public void EndMapChange()
        {
            if (Use(GG1Members.MapChange) is { } gg1)
                gg1.Members.Write(GG1Members.MapIsChanging, gg1.Plugin, false);
        }

        public void ForgetNextMap()
        {
            if (Use(GG1Members.NextMap) is { } gg1)
                gg1.Members.Write(GG1Members.RoundEndMap, gg1.Plugin, null);
        }

        // Makes GG1 read its map file in the same frame, so a new entry can be used straight away. Else its reloadmaps command.
        public void ReloadNow()
        {
            if (Use(GG1Members.Reload) is { } gg1)
                gg1.Members.Call(GG1Members.ReloadMapcycle, gg1.Plugin);
            else
                Server.ExecuteCommand("reloadmaps");
        }

        // GG1's !nominate only shows its message when nominations are closed
        public void ShowWhyNominationsClosed(CCSPlayerController player)
        {
            if (Use(GG1Members.ClosedMessage) is { } gg1)
                gg1.Members.Call(GG1Members.Nominate, gg1.Plugin, player, "nominate");
        }

        // GG1's own checks for nominating, which its TryNominate leaves to the caller. Without them, only a running vote closes.
        public bool NominationsOpen()
        {
            if (Use(GG1Members.NominationRules) is not { } gg1)
                return !VoteInProgress();

            object? settings = VoteSettings(gg1);
            bool allowed = settings == null || gg1.Members.Read(GG1Members.AllowNominate, settings) is not false;
            int limit = settings == null ? 5 : gg1.Members.Read(GG1Members.MapsInVote, settings) as int? ?? 5;
            int nominated = gg1.Members.Read<List<string>>(GG1Members.NominatedMaps, gg1.Plugin)?.Count ?? 0;
            return allowed && !VoteInProgress() && !NextMapChosen() && nominated < limit;
        }

        // GG1's list of nominations (the same list all map). Null when it can't be read: the limit of one nominated mode is off.
        public List<string>? NominatedMaps()
        {
            if (Use(GG1Members.ModeLimit) is not { } gg1)
                return null;
            return gg1.Members.Read<List<string>>(GG1Members.NominatedMaps, gg1.Plugin);
        }

        // The player's own nomination, "" when they have none
        public string Proposal(CCSPlayerController player)
        {
            if (Use(GG1Members.ModeLimit) is not { } gg1 || PlayerEntry(gg1, player.Slot) is not { } entry)
                return "";
            return gg1.Members.Read<string>(GG1Members.ProposedMaps, entry) ?? "";
        }

        // Takes nominations back, returning the players who lost theirs
        public List<int> RemoveNominations(IEnumerable<string> keys)
        {
            var removed = new List<int>();
            if (Use(GG1Members.ModeLimit) is not { } gg1)
                return removed;

            List<string>? nominated = gg1.Members.Read<List<string>>(GG1Members.NominatedMaps, gg1.Plugin);
            Array? players = gg1.Members.Read<Array>(GG1Members.Players, gg1.Plugin);
            foreach (string key in keys)
            {
                nominated?.Remove(key);
                for (int slot = 0; players != null && slot < players.Length; slot++)
                {
                    object? entry = players.GetValue(slot);
                    if (entry != null && gg1.Members.Read<string>(GG1Members.ProposedMaps, entry) == key)
                    {
                        gg1.Members.Write(GG1Members.ProposedMaps, entry, "");
                        removed.Add(slot);
                    }
                }
            }
            return removed;
        }

        // GG1's own nomination, for a map or mode entry of its pool
        public void Nominate(CCSPlayerController player, string key)
        {
            if (Use(GG1Members.ModeNominations) is { } gg1)
                gg1.Members.Call(GG1Members.TryNominate, gg1.Plugin, player, key);
        }

        // GG1's rules for one entry: player limits, recently played, nomination cooldown. Null when it isn't in GG1's pool,
        // true when the rules can't be read.
        public bool? AllowsNomination(string key)
        {
            if (Use(GG1Members.NominationRules) is not { } gg1 || gg1.Members.Call(GG1Members.ActiveMapPool, gg1.Plugin) is not IDictionary pool)
                return true;
            if (!pool.Contains(key))
                return null;

            object? info = pool[key];
            int players = Math.Max(gg1.Members.Call(GG1Members.RealClientCount, null, false) as int? ?? 0, 1);
            int min = info == null ? 0 : gg1.Members.Read<int>(GG1Members.MinPlayers, info);
            int max = info == null ? 0 : gg1.Members.Read<int>(GG1Members.MaxPlayers, info);
            if ((min != 0 && players < min) || (max != 0 && players > max))
                return false;

            string lower = key.ToLower();
            if (gg1.Members.Read<List<string>>(GG1Members.PlayedMaps, gg1.Plugin)?.Contains(lower) == true)
                return false;

            object? settings = VoteSettings(gg1);
            bool cooldown = settings != null && gg1.Members.Read<int>(GG1Members.RememberNominatedMaps, settings) > 0;
            return !(cooldown && gg1.Members.Read<List<string>>(GG1Members.RecentlyNominated, gg1.Plugin)?.Contains(lower) == true);
        }

        // Starts GG1's vote with a hand-picked list, like an admin's: its own vote start, and the winner changes the map right
        // after the vote. pick gets the vote's size and returns the entries, or null to not start.
        public bool StartVote(CCSPlayerController player, Func<int, List<string>?> pick)
        {
            if (Use(GG1Members.ModeVote) is not { } gg1)
                return false;

            object? menuMode = gg1.Members.Call(GG1Members.VoteMenuMode, gg1.Plugin);
            object? changeNow = gg1.Members.EnumValue(GG1Members.ChangeNow);
            List<string>? selected = PlayerEntry(gg1, player.Slot) is { } entry ? gg1.Members.Read<List<string>>(GG1Members.SelectedMaps, entry) : null;
            object? settings = VoteSettings(gg1);
            if (menuMode == null || changeNow == null || selected == null || settings == null)
            {
                _logger.LogWarning("GG1MapChooser's vote settings or this player's entry are empty: no mode vote");
                return false;
            }

            int size = gg1.Members.Read(GG1Members.MapsInVote, settings) as int? ?? 5;
            int duration = gg1.Members.Read(GG1Members.VotingTime, settings) as int? ?? 25;
            List<string>? entries = pick(size);
            if (entries == null)
                return false;

            // GG1 takes the vote's entries from the list in its call. Emptied after, also when it fails: left there, they would
            // show in this player's next vote.
            selected.Clear();
            selected.AddRange(entries);
            try
            {
                gg1.Members.Call(GG1Members.BeginMapVote, gg1.Plugin, player, duration, changeNow, menuMode, "GameModeManager mode vote");
            }
            finally
            {
                selected.Clear();
            }
            return true;
        }

        // GG1's per-mode vote options, set from mode cfgs: GG1 has them only in its config, but reads them while running
        public void SetExtendInVote(bool enabled)
        {
            if (Use(GG1Members.VoteOptions) is { } gg1 && VoteSettings(gg1) is { } settings)
                gg1.Members.Write(GG1Members.ExtendMapInVote, settings, enabled);
        }

        // Null when it can't be read
        public bool? ExtendInVote()
        {
            return Use(GG1Members.VoteOptions) is { } gg1 && VoteSettings(gg1) is { } settings ? gg1.Members.Read(GG1Members.ExtendMapInVote, settings) as bool? : null;
        }

        // Null when it can't be read
        public bool? RoundWinVote()
        {
            if (Use(GG1Members.VoteOptions) is not { } gg1 || WinDrawSettings(gg1) is not { } settings)
                return null;
            return gg1.Members.Read(GG1Members.VoteDependsOnRoundWins, settings) as bool?;
        }

        public void SetRoundWinVote(bool enabled)
        {
            if (Use(GG1Members.VoteOptions) is { } gg1 && WinDrawSettings(gg1) is { } settings)
                gg1.Members.Write(GG1Members.VoteDependsOnRoundWins, settings, enabled);
        }

        // !maps is GameModeManager's menu: without this, GG1's css_maps would run too and open its own
        public void ReleaseMapsCommand()
        {
            if (Use(GG1Members.MapsCommand) is not { } gg1)
                return;

            MethodInfo command = gg1.Members.Method(GG1Members.MapMenuCommand);
            gg1.Plugin.RemoveCommand("css_maps", command.CreateDelegate<CommandInfo.CommandCallback>(gg1.Plugin));
        }

        // For css_gmm_status
        public string Status()
        {
            if (Members is { } members)
                return $"found, {members.Status()}{(_voteGuardBroken ? "; its API has no GGMC_IsVoteInProgress" : "")}";
            return _apiMissing ? "MISSING shared/ggmcAPI/ggmcAPI.dll, no map votes" : "MISSING, no map votes";
        }

        private static object? PlayerEntry((BasePlugin Plugin, PluginBinding Members) gg1, int slot)
        {
            return gg1.Members.Read(GG1Members.Players, gg1.Plugin) is Array players && slot >= 0 && slot < players.Length ? players.GetValue(slot) : null;
        }

        private static object? VoteSettings((BasePlugin Plugin, PluginBinding Members) gg1)
        {
            object? config = gg1.Members.Read(GG1Members.PluginConfig, gg1.Plugin);
            return config == null ? null : gg1.Members.Read(GG1Members.VoteSettings, config);
        }

        private static object? WinDrawSettings((BasePlugin Plugin, PluginBinding Members) gg1)
        {
            object? config = gg1.Members.Read(GG1Members.PluginConfig, gg1.Plugin);
            return config == null ? null : gg1.Members.Read(GG1Members.WinDrawSettings, config);
        }
    }
}
