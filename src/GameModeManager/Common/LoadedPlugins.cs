// Included libraries
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Plugin;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // The plugins CounterStrikeSharp has loaded now. It keeps that list to itself, so it's read through CssInternals, like
    // the web panel's plugin list; Read() is null when a CounterStrikeSharp update changed it. Plugins can be loaded and
    // unloaded at any time (Kus's mode cfgs load MatchZy with css_plugins load), so callers ask when they need to know.
    public static class LoadedPlugins
    {
        // Define class properties
        // A loaded plugin: its name, its file's name, and the plugin itself
        public record Info(string ModuleName, string FileName, IPlugin? Plugin = null)
        {
            public bool Matches(string name) => name.Equals(ModuleName, StringComparison.OrdinalIgnoreCase) || name.Equals(FileName, StringComparison.OrdinalIgnoreCase);
        }

        // MatchZy runs its own pauses, timeouts, ready-up and warmup. GameModeManager leaves those to it while it's loaded.
        public const string MatchZy = "MatchZy";

        private static List<Info>? _cached;
        private static DateTime _cachedUntil;

        // Define class methods
        public static List<Info>? Read()
        {
            return CssInternals.PluginContexts()?
                .Where(context => context.State == CounterStrikeSharp.API.Core.Plugin.PluginState.Loaded)
                .Select(context => new Info(context.Plugin?.ModuleName ?? "", Path.GetFileNameWithoutExtension(context.FilePath ?? ""), context.Plugin))
                .ToList();
        }

        // Whether that plugin is loaded. Read at most once a second, since warmup checks every second. False when the list
        // can't be read.
        public static bool IsLoaded(string name) => Find(name) != null;

        // It was unloaded, or never loaded. False when the list can't be read: then what it registered is all there is to go by
        public static bool IsUnloaded(string name) => Find(name) == null && _cached is { Count: > 0 };

        // Read again at the next question: at a server start plugins load within the second a list is kept for
        public static void Refresh() => _cachedUntil = DateTime.MinValue;

        // A setting or action's "// conflicts: MatchZy, Other": one of those plugins is loaded, so it's hidden from the menus
        public static bool AnyLoaded(string names)
        {
            return names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(IsLoaded);
        }

        // A setting or action's "// requires: SomePlugin, Other": every one is loaded (true when it names none)
        public static bool AllLoaded(string names)
        {
            return names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(IsLoaded);
        }

        // The name in what css_plugins is given: "plugins/disabled/MatchZy/MatchZy.dll" is MatchZy
        public static string NameIn(string plugin)
        {
            string name = plugin[(plugin.LastIndexOfAny(new[] { '/', '\\' }) + 1)..];
            return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        }

        // That plugin, when it's loaded
        public static IPlugin? Find(string name)
        {
            if (DateTime.UtcNow >= _cachedUntil)
            {
                try
                {
                    _cached = Read();
                }
                catch (Exception)
                {
                    _cached = null;
                }
                _cachedUntil = DateTime.UtcNow.AddSeconds(1);
            }
            return _cached?.FirstOrDefault(plugin => plugin.Matches(name))?.Plugin;
        }
    }
}
