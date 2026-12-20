// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define interface
    /// <summary>
    /// A game mode from GameModeManager's config (GameModes.List), or a warmup mode. Two modes are equal when they have the same
    /// name and cfg (any case), the same default map and the same map groups, in any order.
    /// </summary>
    public interface IMode
    {
        // Define interface properties
        /// <summary>The mode's name, like "Casual".</summary>
        public string Name { get; }

        /// <summary>The cfg the mode runs, from the cfg folder, like "casual.cfg".</summary>
        public string Config { get; }

        /// <summary>The map the mode starts on. Null: a random one of its maps.</summary>
        public IMap? DefaultMap { get; }

        // The defaults read the old members, so a type built for an older version still loads
#pragma warning disable CS0618
        /// <summary>Every map in the mode's map groups: a read-only view that always shows GameModeManager's current list.</summary>
        public IReadOnlySet<IMap> MapSet => Maps.AsReadOnly();

        /// <summary>The mode's map groups: a read-only view that always shows GameModeManager's current list.</summary>
        public IReadOnlySet<IMapGroup> MapGroupSet => MapGroups.AsReadOnly();
#pragma warning restore CS0618

        /// <summary>Every map in the mode's map groups. It's GameModeManager's own set, so changing it changes the mode.</summary>
        [Obsolete("Use MapSet. Removed in 3.0.")]
        public HashSet<IMap> Maps { get; }

        /// <summary>The mode's map groups. It's GameModeManager's own set, so changing it changes the mode.</summary>
        [Obsolete("Use MapGroupSet. Removed in 3.0.")]
        public HashSet<IMapGroup> MapGroups { get; }

        // Define interface methods
        /// <summary>Empties the mode. It's GameModeManager's own mode, so this changes what GameModeManager uses.</summary>
        [Obsolete("Changes GameModeManager's own mode. Removed in 3.0.")]
        public void Clear();

        /// <summary>From the name and cfg (any case), so equal modes have the same hash.</summary>
        public int GetHashCode();

        /// <summary>True for a mode with the same name and cfg (any case), default map and map groups (in any order).</summary>
        public bool Equals(object? obj);
    }
}
