// Included libraries
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Modes
{
    // Define class
    // Equal modes have the same name and cfg (any case), the same default map and the same map groups, in any order
    public class Mode : IMode, IEquatable<IMode>
    {
        // Define class properties
        public string Name { get; set; }
        public string Config { get; set; }
        public HashSet<IMap> Maps { get; set; }
        public IMap? DefaultMap { get; set; }
        public HashSet<IMapGroup> MapGroups { get; set; }
        public IReadOnlySet<IMap> MapSet => Maps.AsReadOnly();                 // Views of the sets that other plugins can't change
        public IReadOnlySet<IMapGroup> MapGroupSet => MapGroups.AsReadOnly();

        // Define class constructors
        public Mode(string name, string configFile, HashSet<IMapGroup> mapGroups)
        {
            Name = name;
            Config = configFile;
            MapGroups = mapGroups;
            Maps = CreateMapList(MapGroups);
        }
        public Mode(string name, string configFile, IMap? defaultMap, HashSet<IMapGroup> mapGroups)
        {
            Name = name;
            Config = configFile;
            MapGroups = mapGroups;
            Maps = CreateMapList(MapGroups);
            DefaultMap = defaultMap;
        }

        // Define class methods
        public void Clear()
        {
            Name = "";
            Config = "";
            DefaultMap = null;
            MapGroups = new HashSet<IMapGroup>();
        }

        public bool Equals(IMode? other)
        {
            if (other == null) return false;
            if (ReferenceEquals(this, other)) return true;
            return Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase)
                && Config.Equals(other.Config, StringComparison.OrdinalIgnoreCase)
                && ((DefaultMap == null && other.DefaultMap == null) || (DefaultMap != null && DefaultMap.Equals(other.DefaultMap)))
                && MapGroups.SetEquals(other.MapGroupSet);
        }

        // Every comparison as an object (IMode.Equals, HashSet, Dictionary, LINQ) uses the same rule
        public override bool Equals(object? obj) => obj is IMode mode && Equals(mode);

        // By name and cfg only: equal modes always share both, and neither changes when maps or groups do
        public override int GetHashCode()
        {
            return HashCode.Combine(Name.GetHashCode(StringComparison.OrdinalIgnoreCase), Config.GetHashCode(StringComparison.OrdinalIgnoreCase));
        }

        public HashSet<IMap> CreateMapList(HashSet<IMapGroup> mapGroups)
        {
            HashSet<IMap> _maps = new HashSet<IMap>();

            foreach (IMapGroup mapGroup in mapGroups)
            {
                foreach (IMap map in mapGroup.MapSet)
                    _maps.Add(map);
            }
            return _maps;
        }
    }
}