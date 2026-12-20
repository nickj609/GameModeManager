// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define interface
    /// <summary>A cfg in the actions folder: something that runs once, like adding a bot or swapping teams.</summary>
    public interface IGameAction
    {
        // Define interface properties
        /// <summary>The name players see.</summary>
        public string Name { get; }

        /// <summary>The actions menu page it's on. "" = the first page.</summary>
        public string Group { get; }

        /// <summary>Its cfg, as exec takes it, like "actions/swap_teams.cfg".</summary>
        public string File { get; }
    }
}
