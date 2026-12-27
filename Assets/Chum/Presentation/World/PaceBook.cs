namespace Chum.Presentation
{
    /// <summary>How steadily the game has run so far, for the line on the board that testers read out. A number for this moment says little: it is always fine at the board.</summary>
    public sealed class PaceBook
    {
        const float Stretch = 10, Seen = 0.050f;
        float window; int frames;

        /// <summary>Frames per second in the slowest ten seconds. 0 = too early to tell.</summary>
        public float Slowest { get; private set; }
        /// <summary>Frames that took so long that nobody misses it.</summary>
        public int Jolts { get; private set; }

        /// <summary>Once per frame while the game can be seen.</summary>
        public void Step(float seconds)
        {
            if (seconds > 1) { window = 0; frames = 0; return; } // the headset was off somebody's head
            if (seconds >= Seen) Jolts++;
            window += seconds; frames++; if (window < Stretch) return;
            float pace = frames / window; if (Slowest == 0 || pace < Slowest) Slowest = pace; window = 0; frames = 0;
        }
    }
}
