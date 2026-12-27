// Included libraries
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Integrations.Store
{
    // Define class
    // css_store_hidelegs true, in a mode's cfg: players wearing an agent from cs2-store don't see their own legs in that mode.
    // The store puts agents on just after each spawn and shows the legs again, over what SharpTimer hides on surf. Each item has
    // its own "disable_leg", the same in every mode, so it's switched here in the store's running items, never in its file.
    public class StoreLegs : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private readonly ILogger<StoreLegs> _logger;

        // Define class constructor
        public StoreLegs(ILogger<StoreLegs> logger)
        {
            _logger = logger;
        }

        // Define class properties
        private const string AgentType = "playerskin";
        private const string LegsKey = "disable_leg";
        private readonly List<(Dictionary<string, string> Item, string? Value)> _changed = new();   // With the value to put back

        // What this mode's cfg set, for the next load on this map (ReloadState): the cfg doesn't run again
        public bool Hidden { get; private set; }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            plugin.AddCommand("css_store_hidelegs", "Hides the legs of cs2-store's agents in this mode. Usage: css_store_hidelegs <true|false>", OnHideLegsCommand);
        }

        // Define class methods
        // A new mode starts with the store's own values. Also called from Plugin.Unload
        public void Reset()
        {
            Hidden = false;
            Show(_changed);
        }

        // Applies from each player's next spawn. Without cs2-store there's nothing to hide
        public void Hide()
        {
            Hidden = true;
            try
            {
                if (StoreLink.Api() is { } api)
                    Hide(StoreLink.ItemsOfType(api, AgentType), _changed);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _logger.LogWarning("[Store] css_store_hidelegs: {Message}", (error.InnerException ?? error).Message);
            }
        }

        // Skips the items that hide them already, so a second call changes nothing and forgets nothing
        public static void Hide(IEnumerable<Dictionary<string, string>> agents, List<(Dictionary<string, string> Item, string? Value)> changed)
        {
            foreach (Dictionary<string, string> agent in agents)
            {
                string? value = agent.GetValueOrDefault(LegsKey);
                if (value is "true" or "1")
                    continue;
                changed.Add((agent, value));
                agent[LegsKey] = "true";
            }
        }

        public static void Show(List<(Dictionary<string, string> Item, string? Value)> changed)
        {
            foreach ((Dictionary<string, string> agent, string? value) in changed)
            {
                if (value == null)
                    agent.Remove(LegsKey);
                else
                    agent[LegsKey] = value;
            }
            changed.Clear();
        }

        // Define command handlers
        [CommandHelper(minArgs: 1, usage: "<true|false>", whoCanExecute: CommandUsage.SERVER_ONLY)]
        public void OnHideLegsCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (!bool.TryParse(command.ArgByIndex(1), out bool hide))
                return;
            if (hide)
                Hide();
            else
                Reset();
        }
    }
}
