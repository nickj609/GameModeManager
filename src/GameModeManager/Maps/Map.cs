// Included libraries
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Maps
{
    // Define class
    // Equal maps have the same name (any case) and workshop ID. The display name isn't compared: a map can have a different one
    // in each map group.
    public class Map : IMap
    {
        // Define class properties
        public string Name { get; set; }
        public long WorkshopId { get; set; }
        public string DisplayName { get; set; }

        // Define class constructors
        public Map(string _name)
        {
            Name = _name;
            WorkshopId = -1;
            DisplayName = _name;
        }

        public Map(string _name, long _workshopId)
        {
            Name = _name;
            DisplayName = _name;
            WorkshopId = _workshopId;
        }

        public Map(string _name, string _displayName)
        {
            Name = _name;
            WorkshopId = -1;
            DisplayName = _displayName;
        }

        public Map(string _name, long _workshopId, string _displayName)
        {
            Name = _name;
            WorkshopId = _workshopId;
            DisplayName = _displayName;
        }

        // Define class methods
        public void Clear()
        {
            Name = "";
            WorkshopId = -1;
            DisplayName = "";
        }

        public bool Equals(IMap? other)
        {
            if (other == null) return false;
            return Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase) && WorkshopId.Equals(other.WorkshopId);
        }

        // Every comparison as an object (IMap.Equals, HashSet, Dictionary, LINQ) uses the same rule
        public override bool Equals(object? obj) => obj is IMap map && Equals(map);

        public override int GetHashCode()
        {
            return HashCode.Combine(Name.GetHashCode(StringComparison.OrdinalIgnoreCase), WorkshopId.GetHashCode());
        }
    }
}