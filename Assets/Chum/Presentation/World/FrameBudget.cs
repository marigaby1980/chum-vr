using System;

namespace Chum.Presentation
{
    /// <summary>
    /// Decides how sharp the picture may be so that a headset never has to wait for it. Late pictures make people sick; slightly softer ones
    /// nobody notices. It gives way within a few seconds, takes sharpness back slowly, and slower still wherever that went wrong before.
    /// </summary>
    public sealed class FrameBudget
    {
        public const int Softest = 3;
        /// <summary>0 = full sharpness.</summary>
        public int Level { get; private set; }

        readonly float pace; float second, gpu, calm, patience = 20, sinceSharper = 1000; int frames, late, badSeconds;

        /// <param name="pace">Seconds a frame may take: 1/72 on most headsets.</param>
        public FrameBudget(float pace, int level) { this.pace = pace; Level = Math.Clamp(level, 0, Softest); }

        /// <summary>Call once a frame. frame = seconds since the last one; graphics = seconds the graphics chip needed, 0 if unknown. True when Level changed.</summary>
        public bool Step(float frame, float graphics)
        {
            // Loading, a menu of the headset, the headset taken off: that says nothing about the game.
            if (frame > 0.2f || frame <= 0) { second = gpu = 0; frames = late = 0; return false; }
            second += frame; gpu += graphics; frames++; if (frame > pace * 1.4f) late++;
            if (second < 1) return false;
            float share = (float)late / frames; bool chipIsBored = gpu > 0 && gpu / frames < pace * 0.7f; second = gpu = 0; frames = late = 0; sinceSharper++;
            if (share > 0.10f)
            {
                calm = 0; if (++badSeconds < 2 || Level == Softest || chipIsBored) return false; // a softer picture only helps the graphics chip
                badSeconds = 0; if (sinceSharper < 15) patience = Math.Min(patience * 2, 600);
                Level++; return true;
            }
            badSeconds = 0; calm = share < 0.02f ? calm + 1 : 0;
            if (Level == 0 || calm < patience) return false;
            calm = 0; sinceSharper = 0; Level--; return true;
        }
    }
}
