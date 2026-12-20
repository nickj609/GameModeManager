// Declare namespace
namespace GameModeManager.Shared.Models
{
    // Define interface
    /// <summary>
    /// A setting with a choice of values, like a round time of 2, 5 or 10 minutes: cfg files that share a "// setting: ..." header.
    /// Set it with IGameModeControl.SetValue.
    /// </summary>
    public interface IValueSetting
    {
        // Define interface properties
        /// <summary>The setting's name, from its "// setting: ..." header.</summary>
        public string Name { get; }

        /// <summary>The settings menu page it's on. "" = the first page.</summary>
        public string Group { get; }

        /// <summary>The values' labels, like "5 minutes", in menu order.</summary>
        public IReadOnlyList<string> Values { get; }
    }
}
