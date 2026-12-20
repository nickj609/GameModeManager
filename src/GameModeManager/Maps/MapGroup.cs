// Included libraries
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Maps
{
    // Define class
    // Equal map groups have the same name (any case) and the same maps, in any order
    public class MapGroup : IMapGroup, IEquatable<IMapGroup>
    {
        // Define class properties
        public string Name { get; set; }
        public HashSet<IMap> Maps { get; set; }
        public IReadOnlySet<IMap> MapSet => Maps.AsReadOnly(); // A view of the set that other plugins can't change

        // Define class constructors
        public MapGroup(string _name)
        {
            Name = _name;
            Maps = new HashSet<IMap>();
        }

        public MapGroup(string _name, HashSet<IMap> _maps)
        {
            Name = _name;
            Maps = _maps;
        }

        // Define class methods
        public void Clear()
        {
            Name = "";
            Maps = new HashSet<IMap>();
        }
        public bool Equals(IMapGroup? other)
        {
            if (other == null) return false;
            if (ReferenceEquals(this, other)) return true;
            return Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase) && Maps.SetEquals(other.MapSet);
        }

        // Every comparison as an object (IMapGroup.Equals, HashSet, Dictionary, LINQ) uses the same rule
        public override bool Equals(object? obj) => obj is IMapGroup group && Equals(group);

        // By name only: equal groups always share it, and it doesn't change when maps are added
        public override int GetHashCode()
        {
            return Name.GetHashCode(StringComparison.OrdinalIgnoreCase);
        }
    }
}