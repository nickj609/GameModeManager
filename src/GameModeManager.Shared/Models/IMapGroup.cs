// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define interface
    /// <summary>
    /// A map group from gamemodes_server.txt. Two map groups are equal when they have the same name (any case) and the same
    /// maps, in any order.
    /// </summary>
    public interface IMapGroup
    {
        // Define interface properties
        /// <summary>The map group's name, like "mg_active".</summary>
        public string Name { get; }

        // The default reads the old member, so a type built for an older version still loads
#pragma warning disable CS0618
        /// <summary>The group's maps: a read-only view that always shows GameModeManager's current list.</summary>
        public IReadOnlySet<IMap> MapSet => Maps.AsReadOnly();
#pragma warning restore CS0618

        /// <summary>The group's maps. It's GameModeManager's own set, so changing it changes the map group.</summary>
        [Obsolete("Use MapSet. Removed in 3.0.")]
        public HashSet<IMap> Maps { get; }

        // Define interface methods
        /// <summary>Empties the map group. It's GameModeManager's own map group, so this changes what GameModeManager uses.</summary>
        [Obsolete("Changes GameModeManager's own map group. Removed in 3.0.")]
        public void Clear();

        /// <summary>From the name (any case), so equal map groups have the same hash.</summary>
        public int GetHashCode();

        /// <summary>True for a map group with the same name (any case) and the same maps, in any order.</summary>
        public bool Equals(object? obj);
    }
}
