// Included libraries
using CounterStrikeSharp.API.Modules.Menu;

// Declare namespace
namespace GameModeManager.Integrations.SimpleAdmin
{
    // Define class
    // PMM_SimpleAdmin draws "›" on a row only once it has seen that row open a page: CS2-SimpleAdmin doesn't say which rows do,
    // so it learns from clicks (Plugin._arrows, by page title and row text), and forgets on a restart. GameModeManager knows
    // its own submenus, so it tells PMM_SimpleAdmin as it adds them, and their arrows show from the first look.
    // PMM_SimpleAdmin isn't changed: its members (SimpleAdminMembers.RowArrows) are checked once in each loaded copy, and the
    // key is made by its own ArrowKey(title, option), so the two always agree. If an update changed one, that's logged once
    // and rows fall back to learning from clicks.
    public static class SimpleAdminArrows
    {
        // Define class properties
        private static readonly PluginBinder Binder = new(SimpleAdminMembers.PanelContract);

        public static int Learned { get; private set; } // Arrows set since the plugin loaded, for css_gmm_status

        // Define class methods
        // The row "text" on the page titled "title" opens a page. Does nothing when PMM_SimpleAdmin isn't loaded.
        public static void Learn(string title, string text)
        {
            try
            {
                if (Binder.For(SimpleAdminMembers.RowArrows) is not PluginBinding members)
                    return;
                if (members.Read(SimpleAdminMembers.PanelInstance, null) is not object plugin || members.Read(SimpleAdminMembers.Arrows, plugin) is not IDictionary<string, bool> arrows)
                    return;

                var option = new ChatMenuOption(text, false, (_, _) => { });
                if (members.Call(SimpleAdminMembers.ArrowKey, null, title, option) is string key)
                {
                    arrows[key] = true;
                    Learned++;
                }
            }
            catch (Exception)
            {
                // Its own learning from clicks still works
            }
        }

        // PMM_SimpleAdmin's members in its last loaded copy, or null when it isn't installed
        public static PluginBinding? Members() => Binder.Binding();

        // For css_gmm_status
        public static string Status()
        {
            return Members() is PluginBinding members
                ? $"found, {members.Status()}, arrows set: {Learned}"
                : "not installed, the admin panel uses CS2-SimpleAdmin's menus";
        }
    }
}
