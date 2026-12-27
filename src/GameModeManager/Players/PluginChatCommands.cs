// Included libraries
using System.Reflection;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Core.Commands;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Core.Attributes.Registration;

// Declare namespace
namespace GameModeManager.Players
{
    // Define class
    // The chat commands plugins add, for !game's Mode Commands: the ones this player can run by picking a row. Every plugin's
    // commands are in CounterStrikeSharp's public list. One that checks admins in its own code can't be told apart.
    public static class PluginChatCommands
    {
        // Define class properties
        private const string Prefix = "css_";

        // Define class methods
        // Those of these plugins that are loaded now, by name and without the "!". On the game thread.
        public static List<string> For(CCSPlayerController player, IEnumerable<string> plugins)
        {
            var names = new List<string>();
            foreach (string plugin in plugins)
            {
                // MatchZy has some hundred, half of them for admins, which it checks itself. !matchzy has the ones that fit the
                // player and the match.
                if (plugin.Equals(LoadedPlugins.MatchZy, StringComparison.OrdinalIgnoreCase))
                {
                    if (MatchZyMatch.Loaded)
                        names.Add("matchzy");
                }
                else if (LoadedPlugins.Find(plugin) is BasePlugin loaded)
                    names.AddRange(Names(loaded.CommandDefinitions, command => CanRun(command, player)));
            }
            return names.Distinct().Order(StringComparer.Ordinal).ToList();
        }

        // Left out: other console commands, the server's own, a plugin's ConVars (CounterStrikeSharp adds those as commands of its
        // own), and those that only answer how to use them without an argument. A command with several names (!guns, !gun) is there
        // once, under its first.
        internal static List<string> Names(IEnumerable<CommandDefinition> commands, Func<CommandDefinition, bool> canRun)
        {
            var names = new List<string>();
            var added = new HashSet<Delegate>();
            foreach (CommandDefinition command in commands)
            {
                if (command.Callback == null || command.Name.Length <= Prefix.Length || !command.Name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (command.Callback.Method.Module.Assembly == typeof(BasePlugin).Assembly)
                    continue;

                var helper = command.Callback.Method.GetCustomAttribute<CommandHelperAttribute>();
                if (helper != null && (helper.WhoCanExcecute == CommandUsage.SERVER_ONLY || helper.MinArgs > 0))
                    continue;

                if (!added.Contains(command.Callback) && canRun(command))
                {
                    added.Add(command.Callback);
                    names.Add(command.Name[Prefix.Length..].ToLowerInvariant());
                }
            }
            return names;
        }

        // As CounterStrikeSharp decides when the command runs: admin_overrides.json, else what the plugin asks for
        private static bool CanRun(CommandDefinition command, CCSPlayerController player)
        {
            string name = command.Name.ToLower();
            IEnumerable<BaseRequiresPermissions> needed = command.Callback.Method.GetCustomAttributes<BaseRequiresPermissions>();
            if (AdminManager.CommandIsOverriden(name))
            {
                string[] flags = AdminManager.GetPermissionOverrides(name);
                needed = new BaseRequiresPermissions[] { AdminManager.GetCommandOverrideData(name)?.CheckType == "all" ? new RequiresPermissions(flags) : new RequiresPermissionsOr(flags) };
            }

            foreach (BaseRequiresPermissions permissions in needed.Where(permissions => permissions.Permissions.Count > 0))
            {
                permissions.Command = name;
                if (!permissions.CanExecuteCommand(player))
                    return false;
            }
            return true;
        }
    }
}
