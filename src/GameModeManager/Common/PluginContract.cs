// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // Something GameModeManager does with another plugin, and the members it needs. A missing member turns off the features
    // that need it, and nothing else. Its name finishes "..., so {name} is off" in the log.
    public sealed class PluginFeature
    {
        // Define class properties
        public string Name { get; }
        public IReadOnlyList<PluginMember> Members { get; }

        // Define class constructor
        public PluginFeature(string name, params PluginMember[] members)
        {
            Name = name;
            Members = members;
        }
    }

    // Define enum
    // Where CI finds a contract's assembly: GameModeManager's release zip, the CounterStrikeSharp package it builds against,
    // or only on a server (tools/IntegrationCheck --server)
    public enum ContractSource
    {
        Bundle,
        CounterStrikeSharp,
        Server
    }

    // Define class
    // Every member GameModeManager uses in one assembly of another plugin, grouped by feature. File is where a server has
    // that assembly, under addons/counterstrikesharp.
    // No other GameModeManager code is used here: tools/IntegrationCheck compiles this file on its own.
    public sealed class PluginContract
    {
        // Define class properties
        public string Plugin { get; }            // As the log and css_gmm_status name it
        public string Assembly { get; }          // The assembly's simple name
        public string File { get; }
        public ContractSource Source { get; }
        public IReadOnlyList<PluginFeature> Features { get; }
        public IReadOnlyList<PluginMember> Members { get; }

        // Define class constructor
        public PluginContract(string plugin, string assembly, string file, ContractSource source, params PluginFeature[] features)
        {
            Plugin = plugin;
            Assembly = assembly;
            File = file;
            Source = source;
            Features = features;
            Members = features.SelectMany(feature => feature.Members).Distinct().ToList();
        }

        // Define class methods
        // The features that need this member
        public IEnumerable<PluginFeature> FeaturesOf(PluginMember member) => Features.Where(feature => feature.Members.Contains(member));
    }
}
