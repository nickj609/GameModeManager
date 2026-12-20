// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define interface
    /// <summary>
    /// A map from gamemodes_server.txt. Two maps are equal when they have the same name (any case) and workshop ID. The display
    /// name isn't compared: a map can have a different one in each map group.
    /// </summary>
    public interface IMap : IEquatable<IMap>
    {
        // Define interface properties
        /// <summary>The map's name, like "de_dust2". A workshop map's name has no "workshop/&lt;id&gt;/" in front.</summary>
        public string Name { get; }

        /// <summary>The map's workshop ID, or -1 when it isn't a workshop map.</summary>
        public long WorkshopId { get; }

        /// <summary>The name players see, like "Dust 2". The map's name when gamemodes_server.txt gives none.</summary>
        public string DisplayName { get; }

        // Define interface methods
        /// <summary>Empties the map. It's GameModeManager's own map, so this changes what GameModeManager uses.</summary>
        [Obsolete("Changes GameModeManager's own map. Removed in 3.0.")]
        public void Clear();

        /// <summary>From the name (any case) and the workshop ID, so equal maps have the same hash.</summary>
        public int GetHashCode();

        /// <summary>True for a map with the same name (any case) and workshop ID.</summary>
        public bool Equals(object? obj);
    }
}
