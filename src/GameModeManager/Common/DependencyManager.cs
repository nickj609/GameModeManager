// Included libraries
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    public class DependencyManager<TPlugin, TConfig>
    {
        // Define class properties
        private List<Type> TypesToAdd { get; set; } = new();
        Type dependencyType = typeof(IPluginDependency<TPlugin, TConfig>);
        private List<IPluginDependency<TPlugin, TConfig>> Dependencies { get; set; } = new();
        private ILogger? _logger;

        // Define class methods
        // Each service on its own: one that throws is logged with its name, and the rest still get the config, load and start
        // the map. Otherwise one failure at a map start skipped every service after it, such as the one resetting the map
        // change flags, and could leave rotation stopped for good.
        public void OnConfigParsed(TConfig config) => Each(Dependencies, service => service.OnConfigParsed(config), "reading the config", _logger);

        public void OnPluginLoad(TPlugin plugin) => Each(Dependencies, service => service.OnLoad(plugin), "loading", _logger);

        public void OnMapStart(string mapName) => Each(Dependencies, service => service.OnMapStart(mapName), $"starting {mapName}", _logger);

        internal static void Each<T>(IEnumerable<T> services, Action<T> call, string what, ILogger? logger) where T : notnull
        {
            foreach (T service in services)
            {
                try
                {
                    call(service);
                }
                catch (Exception error)
                {
                    logger?.LogError(error, "{Service} failed {What}: {Error}", service.GetType().Name, what, error.Message);
                }
            }
        }

        public void LoadDependencies(Assembly assembly)
        {
            var typesToAdd = assembly.GetTypes()
                .Where(x => x.IsClass)
                .Where(dependencyType.IsAssignableFrom);

            TypesToAdd.AddRange(typesToAdd);
        }

        public void AddIt(IServiceCollection collection)
        {
            foreach (var type in TypesToAdd)
                collection.AddSingleton(type);

            collection.AddSingleton(p =>
            {
                Dependencies = TypesToAdd
                    .Where(x => dependencyType.IsAssignableFrom(x))
                    .Select(type => (IPluginDependency<TPlugin, TConfig>)p.GetService(type)!)
                    .ToList();
                _logger = p.GetService<ILoggerFactory>()?.CreateLogger("GameModeManager");

                return this;
            });
        }
    }
}
