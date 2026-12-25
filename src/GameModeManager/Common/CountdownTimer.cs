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
    // A center message every second, "Map changing in 5...", then the action, or the action as many seconds before the end as
    // its change takes by itself (Countdown). The message is built for each player, so it's in their language. The plugin's
    // timer, so an unload or reload stops it rather than leaving it to count down twice.
    public class CountdownTimer
    {
        // Define class dependencies
        private Timer? timer;
        private readonly Countdown countdown;
        private readonly Action callback;

        // Define class constructor
        public CountdownTimer(BasePlugin plugin, int delay, Action change, Func<CCSPlayerController, int, string> message, int wait = 0)
        {
            countdown = new Countdown(delay, wait);
            callback = change;
            StartTimer(plugin, message);

            if (countdown.AskNow())
                callback();
        }

        // Define class methods
        private void StartTimer(BasePlugin plugin, Func<CCSPlayerController, int, string> message)
        {
            timer = plugin.AddTimer(1.0f, () => DisplayCountdown(message), TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
        }

        private void DisplayCountdown(Func<CCSPlayerController, int, string> message)
        {
            int seconds = countdown.Next();
            foreach (CCSPlayerController player in PlayerExtensions.ValidPlayers(false))
            {
                // A CounterStrikeSharp center menu redraws itself every tick over the alert, so this player's is closed. Chat and
                // console menus don't cover it and stay open.
                if (CssMenuManager.GetActiveMenu(player) is CenterHtmlMenuInstance)
                    CssMenuManager.CloseActiveMenu(player);
                player.PrintToCenterAlert(message(player, seconds));
            }

            if (countdown.Over)
                KillTimer();
            if (countdown.AskNow())
                callback();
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