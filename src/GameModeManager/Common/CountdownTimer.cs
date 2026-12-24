// Included libraries
using CounterStrikeSharp.API.Core;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;
using TimerFlags = CounterStrikeSharp.API.Modules.Timers.TimerFlags;
using CssMenuManager = CounterStrikeSharp.API.Modules.Menu.MenuManager;
using CenterHtmlMenuInstance = CounterStrikeSharp.API.Modules.Menu.CenterHtmlMenuInstance;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // A center message every second, "Map changing in 5...", then the action. The message is built for each player, so it's
    // in their language. The plugin's timer, so an unload or reload stops it rather than leaving it to count down twice.
    public class CountdownTimer
    {
        // Define class dependencies
        private Timer? timer;
        private float interval;
        private Action? callback;

        // Define class constructor
        public CountdownTimer(BasePlugin plugin, float totalTime, Action onFinish, Func<CCSPlayerController, int, string> message)
        {
            interval = totalTime;
            callback = onFinish;
            StartTimer(plugin, message);
        }

        // Define class methods
        private void StartTimer(BasePlugin plugin, Func<CCSPlayerController, int, string> message)
        {
            timer = plugin.AddTimer(1.0f, () => DisplayCountdown(message), TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
        }

        private void DisplayCountdown(Func<CCSPlayerController, int, string> message)
        {
            foreach (CCSPlayerController player in PlayerExtensions.ValidPlayers(false))
            {
                // A CounterStrikeSharp center menu redraws itself every tick over the alert, so this player's is closed. Chat and
                // console menus don't cover it and stay open.
                if (CssMenuManager.GetActiveMenu(player) is CenterHtmlMenuInstance)
                    CssMenuManager.CloseActiveMenu(player);
                player.PrintToCenterAlert(message(player, (int)interval));
            }

            interval -= 1.0f;

            if (interval <= 0.0f)
            {
                KillTimer();
                callback?.Invoke();
            }
        }
        private void KillTimer()
        {
            if (timer != null)
            {
                timer.Kill();
                timer = null;
            }
        }
    }
}