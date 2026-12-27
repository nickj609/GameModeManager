// Included libraries
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // Listening to other plugins' and the game's commands. CounterStrikeSharp keeps a plugin's listeners by their handler, so
    // one method given to several commands is kept once, and an unload takes only its last command away: the old copy went on
    // answering the others after a reload. Every listener goes through Listen, which gives each command its own handler.
    public static class CommandListeners
    {
        // Define class methods
        public static void Listen(this BasePlugin plugin, string command, CommandInfo.CommandListenerCallback handler, HookMode mode = HookMode.Pre)
        {
            plugin.AddCommandListener(command, Own(handler), mode);
        }

        // A handler equal to no other, which does what this one does
        public static CommandInfo.CommandListenerCallback Own(CommandInfo.CommandListenerCallback handler) => (player, command) => handler(player, command);
    }
}
