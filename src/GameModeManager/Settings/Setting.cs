// Included libraries
using System.Globalization; 
using GameModeManager.Shared.Models;

// Declare namespace
namespace GameModeManager.Settings
{
    // Define class
    // Equal settings have the same name and enable and disable cfgs (any case)
    public class Setting : ISetting, IEquatable<ISetting>
    {
        // Define class properties
        public string Name { get; set; }
        public string Enable { get; set; }
        public string Disable { get; set; }
        public string DisplayName { get; set; }
        public string Permission { get; set; } = ""; // From the cfg header ("// permission: ..."). Empty = @css/cvar
        public bool InVotes { get; set; } = true;    // From the cfg header ("// vote: false" keeps it out of player votes; with a permission, only "// vote: true" lets players vote)
        public string Conflicts { get; set; } = "";  // From the cfg header ("// conflicts: MatchZy"): hidden while one is loaded
        public string Requires { get; set; } = "";   // From the cfg header ("// requires: SomePlugin"): hidden unless all are loaded
        public string Group { get; set; } = "";      // From the cfg header ("// group: ..."): the page it's on. "" = the first page
        public SettingApplies Applies { get; set; } = SettingApplies.Now; // From the cfg header ("// applies: ...")

        // Define class constructors
        public Setting(string name)
        {
            Name = name;
            Enable = "";
            Disable = "";
            DisplayName = FormatSettingName(name);
        }
        public Setting(string name, string enable, string disable)
        {
            Name = name;
            Enable = enable;
            Disable = disable;
            DisplayName = FormatSettingName(name);
        }

        // Define class methods
        public void Clear()
        {
            Name = "";
            Enable = "";
            Disable = "";
        }

        public bool Equals(ISetting? other)
        {
            if (other == null) return false;
            return Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase) && Enable.Equals(other.Enable, StringComparison.OrdinalIgnoreCase) && Disable.Equals(other.Disable, StringComparison.OrdinalIgnoreCase);
        }

        // Every comparison as an object (ISetting.Equals, HashSet, Dictionary, LINQ) uses the same rule
        public override bool Equals(object? obj) => obj is ISetting setting && Equals(setting);

        // By name only: equal settings always share it, and it doesn't change when its cfg files are found while loading
        public override int GetHashCode()
        {
            return Name.GetHashCode(StringComparison.OrdinalIgnoreCase);
        }

        public string FormatSettingName(string name)
        {
            name = name.Replace("_", " ");
            return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name);
        }
    }
}