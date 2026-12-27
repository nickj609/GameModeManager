// Included libraries
using MenuManager;
using System.Reflection;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // A menu row that does something straight away (picks a map, starts a vote, runs a command) instead of opening a page.
    // PanoramaMenuManager draws every plain row with a submenu chevron; one with its AddAction is drawn without it. AddAction
    // isn't in every PanoramaMenuManager version, so it's found at runtime: without it the row is a plain one, as before.
    public static class MenuActions
    {
        // Define class properties
        private static readonly Type[] Signature = { typeof(IMenu), typeof(string), typeof(Action<CCSPlayerController, ChatMenuOption>), typeof(bool) };
        private static IMenuApi? _api;
        private static MethodInfo? _addAction;

        private const int RowLength = 24; // What a row shows: PanoramaMenuManager cuts the rest off, with "..."

        // Define class methods
        // A greyed out row's name and why it is, "de_dust2 · nominated". The first of the notes that fits, else the last, with
        // the name cut: cut by PanoramaMenuManager, the note would be what's lost.
        public static string WithNote(string name, params string[] notes)
        {
            foreach (string note in notes)
                if (name.Length + 3 + note.Length <= RowLength)
                    return $"{name} · {note}";

            string last = notes[^1];
            int room = Math.Max(1, RowLength - 3 - last.Length - 1);
            return $"{name[..Math.Min(room, name.Length)].TrimEnd()}… · {last}";
        }

        public static ChatMenuOption? Add(IMenu? menu, string label, Action<CCSPlayerController, ChatMenuOption> onSelect, bool disabled = false)
        {
            if (menu == null)
                return null;

            IMenuApi? api = MenuFactory.Api;
            if (!ReferenceEquals(api, _api))
            {
                _api = api;
                _addAction = api?.GetType().GetMethod("AddAction", BindingFlags.Public | BindingFlags.Instance, null, Signature, null);
            }

            if (_addAction != null && api != null)
            {
                try
                {
                    return _addAction.Invoke(api, new object[] { menu, label, onSelect, disabled }) as ChatMenuOption;
                }
                catch (TargetInvocationException)
                {
                    // Falls back to a plain row
                }
            }
            return menu.AddMenuOption(label, onSelect, disabled);
        }
    }
}
