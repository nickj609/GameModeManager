// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // The seconds of a countdown to a change. Some changes take a while once asked for (GG1MapChooser always waits 5 seconds):
    // that wait is the countdown's last part, so there's one countdown and the change comes as it ends.
    public sealed class Countdown
    {
        // Define class properties
        private readonly int _wait;
        private bool _asked;

        // Define class constructor
        // delay: how long to count down. wait: how long the change takes by itself once asked for, the least it can count.
        public Countdown(int delay, int wait = 0)
        {
            _wait = wait;
            Left = Math.Max(delay, wait);
        }

        // Define class methods
        public int Left { get; private set; }
        public bool Over => Left <= 0;

        // The number to show for the second that begins
        public int Next()
        {
            return Left--;
        }

        // True once: when only the change's own wait is left
        public bool AskNow()
        {
            if (_asked || Left > _wait)
                return false;

            _asked = true;
            return true;
        }
    }
}
