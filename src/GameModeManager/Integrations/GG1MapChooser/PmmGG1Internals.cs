// Included libraries
using System.Collections;
using System.Reflection;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // What reaches inside PMM_GG1MapChooser, the bridge that draws GG1's votes as a panel: it has no API. Its members
    // (PmmGG1Members) are checked when its code is first found; one that's missing turns off only the feature that needs it.
    // Without the bridge nothing here runs.
    public class PmmGG1Internals : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private ILogger<PmmGG1Internals> _logger;

        // Define class constructor
        public PmmGG1Internals(ILogger<PmmGG1Internals> logger)
        {
            _logger = logger;
        }

        // Define class properties
        // The running bridge, looked for once a map (a Harmony plugin is only replaced by a restart)
        private object? _bridge;
        private bool _looked;
        private PluginBinding? _binding;

        // The bridge's members as found, for css_gmm_status. Null when it isn't installed.
        public PluginBinding? Members
        {
            get
            {
                Find();
                return _binding;
            }
        }

        // Define on map start behavior
        public void OnMapStart(string mapName)
        {
            _bridge = null;
            _looked = false;
        }

        // Define class methods
        private object? Find()
        {
            if (_looked)
                return _bridge;

            _looked = true;
            Assembly? assembly = PluginBinding.FindAssembly(PmmGG1Members.Contract.Assembly);
            if (assembly == null)
            {
                _binding = null;
                return null;
            }

            if (_binding?.Assembly != assembly)
            {
                _binding = PluginBinding.For(PmmGG1Members.Contract, assembly);
                _binding.Log(_logger);
            }
            _bridge = _binding.Has(PmmGG1Members.Instance) ? _binding.Read(PmmGG1Members.Instance, null) : null;
            return _bridge;
        }

        private (object Plugin, PluginBinding Members)? Use(PluginFeature feature)
        {
            object? bridge = Find();
            return bridge != null && _binding!.On(feature) ? (bridge, _binding) : null;
        }

        // A player's game keeps showing a panel through a reconnect, but the bridge forgets them when they leave and never hides
        // it. Only when the bridge's vote and who sees it can be read: otherwise a live vote's panel could be hidden too.
        public void HideVotePanels(CCSPlayerController player)
        {
            if (Use(PmmGG1Members.StalePanels) is not { } bridge)
                return;

            // The bridge forgot this player when they left, so a player in its vote list has been added since: that panel is real
            object? vote = bridge.Members.Read(PmmGG1Members.CurrentVote, bridge.Plugin);
            if (vote != null && bridge.Members.Read<HashSet<int>>(PmmGG1Members.Viewers, vote)?.Contains(player.Slot) == true)
                return;

            // Without this, the bridge skips what it believes it has already sent
            bridge.Members.Call(PmmGG1Members.ForgetSlot, bridge.Plugin, player.Slot);
            bridge.Members.Call(PmmGG1Members.HideVoteFor, bridge.Plugin, player);
            foreach (string panel in new[] { "nm-root", "st-root" })
                bridge.Members.Call(PmmGG1Members.PanelClass, bridge.Plugin, player, panel, "mv-hidden", true);
        }

        // Gives these modes the MODE badge on the vote panel, in the running bridge. Entries set by hand in its config (a
        // picture, another title) are kept.
        public void AddModeBadges(IEnumerable<IMode> modes)
        {
            if (Use(PmmGG1Members.ModeBadges) is not { } bridge)
                return;

            object? config = bridge.Members.Read(PmmGG1Members.BridgeConfig, bridge.Plugin);
            if (config == null || bridge.Members.Read(PmmGG1Members.Maps, config) is not IDictionary maps)
                return;

            foreach (IMode mode in modes.Where(m => !maps.Contains(m.Name)))
            {
                object entry = bridge.Members.New(PmmGG1Members.NewEntry);
                bridge.Members.Write(PmmGG1Members.Title, entry, mode.Name);
                bridge.Members.Write(PmmGG1Members.Badge, entry, "Mode");
                maps.Add(mode.Name, entry);
            }
        }

        // For css_gmm_status
        public string Status()
        {
            return Members is { } members ? $"found, {members.Status()}" : "MISSING, votes won't use panorama";
        }
    }
}
