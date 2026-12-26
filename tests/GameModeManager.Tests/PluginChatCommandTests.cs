using System.Reflection;
using System.Runtime.CompilerServices;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Core.Commands;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using GameModeManager.Players;

namespace GameModeManager.Tests;

// Which of a plugin's commands !game's Mode Commands offers
public sealed class PluginChatCommandTests
{
    private static void Plain(CCSPlayerController? player, CommandInfo info) { }

    private static void Other(CCSPlayerController? player, CommandInfo info) { }

    [CommandHelper(whoCanExecute: CommandUsage.SERVER_ONLY)]
    private static void ForTheServer(CCSPlayerController? player, CommandInfo info) { }

    [CommandHelper(minArgs: 1, usage: "<name>")]
    private static void NeedsAName(CCSPlayerController? player, CommandInfo info) { }

    [CommandHelper(minArgs: 0, usage: "[name]", whoCanExecute: CommandUsage.CLIENT_ONLY)]
    private static void TakesAName(CCSPlayerController? player, CommandInfo info) { }

    [RequiresPermissions("@css/root")]
    private static void ForAdmins(CCSPlayerController? player, CommandInfo info) { }

    private static CommandDefinition Command(string name, CommandInfo.CommandCallback callback) => new(name, "What it does", callback);

    private static List<string> Names(params CommandDefinition[] commands) => PluginChatCommands.Names(commands, _ => true);

    [Fact]
    public void OnlyWhatAPlayerCanPick()
    {
        Assert.Equal(new[] { "guns", "top" }, Names(Command("css_Guns", Plain), Command("sm_guns2", Other), Command("css_", Other),
            Command("css_reload", ForTheServer), Command("css_map", NeedsAName), Command("css_top", TakesAName)));
    }

    // CounterStrikeSharp answers for a plugin's ConVars itself, with a command by the ConVar's name: not something to pick
    [Fact]
    public void AConVarIsNotACommand()
    {
        MethodInfo answers = typeof(BasePlugin).GetNestedTypes(BindingFlags.NonPublic).SelectMany(type => type.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance))
            .Single(method => method.Name.Contains(nameof(BasePlugin.RegisterFakeConVars)) && method.GetParameters().Length == 2 && method.GetParameters()[1].ParameterType == typeof(CommandInfo));
        var callback = answers.CreateDelegate<CommandInfo.CommandCallback>(RuntimeHelpers.GetUninitializedObject(answers.DeclaringType!));
        Assert.Equal(new[] { "guns" }, Names(Command("css_guns", Plain), Command("css_guns_enabled", callback)));
    }

    // !guns and !gun: one row. The same code for two different commands, each with its own values, is two
    [Fact]
    public void AliasesAreOneRow()
    {
        Assert.Equal(new[] { "guns", "help" }, Names(Command("css_guns", Plain), Command("css_gun", Plain), Command("css_help", Other), Command("css_weapons", Plain)));

        CommandInfo.CommandCallback For(string weapon) => (_, _) => GC.KeepAlive(weapon);
        Assert.Equal(new[] { "ak", "awp" }, Names(Command("css_ak", For("ak47")), Command("css_awp", For("awp"))));
    }

    // Each name has its own override in admin_overrides.json, so an alias the player can run stands in for one they can't
    [Fact]
    public void ACommandThePlayerCantRunIsLeftOut()
    {
        CommandDefinition[] commands = { Command("css_admin", ForAdmins), Command("css_locked", Plain), Command("css_open", Plain) };
        Assert.Equal(new[] { "open" }, PluginChatCommands.Names(commands, command => command.Name is not ("css_admin" or "css_locked")));
    }
}
