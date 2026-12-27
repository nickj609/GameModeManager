// Included libraries
using Gameloop.Vdf;
using Gameloop.Vdf.Linq;

// Declare namespace
namespace GameModeManager.Maps
{
    // Define class
    // The map group file (gamemodes_server.txt) as text: its groups and their maps, in order. Comments and anything else
    // between the entries are skipped. No server calls.
    public static class MapGroupFile
    {
        // Define class properties
        // Maps is null when the group has no "maps" block. A map's display name is empty when the file gives none.
        public sealed record Group(string Name, List<(string Name, string DisplayName)>? Maps);

        // Define class methods
        // Null when it has no "mapgroups" block. A file that isn't valid (a missing quote or brace) throws.
        public static List<Group>? Parse(string content)
        {
            VProperty root = VdfConvert.Deserialize(content);
            return Block(root?.Value, "mapgroups")?.OfType<VProperty>()
                .Select(group => new Group(group.Key, Block(group.Value, "maps")?.OfType<VProperty>().Select(map => (map.Key, map.Value.ToString())).ToList()))
                .ToList();
        }

        private static VObject? Block(VToken? parent, string name) =>
            (parent as VObject)?.OfType<VProperty>().FirstOrDefault(p => p.Key.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value as VObject;
    }
}
