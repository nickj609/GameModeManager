// Included libraries
using CounterStrikeSharp.API;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // An empty server hibernates: no timer runs, so nothing that counts down happens until someone joins. What has to happen
    // on an empty server (its rotation, a map change from the web panel) keeps it awake. It sleeps again when the last of them
    // is done, and only if this turned it off: a server.cfg that keeps hibernation off stays that way.
    public static class Hibernation
    {
        // Define class properties
        private static readonly HashSet<string> Awake = new();
        private static bool _turnedOff;

        // Define class methods
        // On the game thread. Again at a map start: the server.cfg may have turned hibernation back on
        public static void Hold(string reason)
        {
            Awake.Add(reason);
            if (!ServerExtensions.IsHibernationEnabled())
                return;
            Server.ExecuteCommand("sv_hibernate_when_empty false");
            _turnedOff = true;
        }

        public static void Release(string reason)
        {
            if (!Awake.Remove(reason) || Awake.Count > 0 || !_turnedOff)
                return;
            Server.ExecuteCommand("sv_hibernate_when_empty true");
            _turnedOff = false;
        }
    }
}
