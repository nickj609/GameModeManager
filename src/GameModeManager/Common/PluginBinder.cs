// Included libraries
using System.Reflection;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // A contract bound to the last loaded copy of its plugin's assembly (a hot reload can leave an older copy loaded), or to
    // the assembly a binder names (the running plugin's). A copy is checked once, and what's missing in it is logged once
    // (PluginBinding.Log), so an integration can ask on every use.
    public sealed class PluginBinder
    {
        // Define class properties
        public PluginContract Contract { get; }
        private readonly Func<Assembly?> _assembly;
        private readonly Func<ILogger?> _logger;
        private readonly object _lock = new();
        private PluginBinding? _binding;

        // Define class constructor
        public PluginBinder(PluginContract contract, Func<Assembly?>? assembly = null, Func<ILogger?>? logger = null)
        {
            Contract = contract;
            _assembly = assembly ?? (() => PluginBinding.FindAssembly(contract.Assembly));
            _logger = logger ?? (() => Plugin.Instance?.Logger);
        }

        // Define class methods
        // The members, or null when the plugin's assembly isn't loaded (it isn't installed)
        public PluginBinding? Binding()
        {
            Assembly? assembly = _assembly();
            if (assembly == null)
                return null;

            lock (_lock)
            {
                if (_binding?.Assembly != assembly)
                {
                    _binding = PluginBinding.For(Contract, assembly);
                    _binding.Log(_logger());
                }
                return _binding;
            }
        }

        // The members when that feature works, else null
        public PluginBinding? For(PluginFeature feature) => Binding() is PluginBinding binding && binding.On(feature) ? binding : null;
    }
}
