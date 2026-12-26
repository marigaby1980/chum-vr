using System;

namespace Chum.Net
{
    /// <summary>
    /// Works out which server moment to draw. It watches when snapshots arrive, stays far enough behind them to hide jitter and
    /// a lost packet, and speeds up or slows down by a few percent to keep that distance. RenderTime never runs backwards, and
    /// only ever skips ahead when the game was asleep for the best part of a second.
    /// </summary>
    sealed class ServerClock
    {
        public const double MinDelay = 0.08, MaxDelay = 0.25;
        const double SnapshotGap = 0.0667;  // snapshots leave on alternate 33 and 67 ms ticks
        const double AsleepFor = 0.75;

        double offset;      // server time minus local time at arrival, averaged: includes the usual travel time
        double jitter = 0.006, loss, delay = 0.1, newest = double.NegativeInfinity;
        int samples, strange;

        public bool Started { get; private set; }
        public double RenderTime { get; private set; }
        /// <summary>How far behind the newest snapshot the world is drawn, in seconds.</summary>
        public double Delay => delay;
        public double Jitter => jitter;
        /// <summary>0..1 share of snapshots that never arrived, lately.</summary>
        public double Loss => loss;

        /// <summary>A snapshot stamped serverTime has just arrived.</summary>
        public void Arrived(double serverTime) => newest = Math.Max(newest, serverTime);

        public void Lost(int packets) => loss += (1 - loss) * Math.Min(1, packets * 0.02);
        public void NotLost() => loss -= loss * 0.02;

        public void Advance(double dt, double localTime)
        {
            // Of several that came in since the last frame only the newest tells the time; the others sat waiting for us.
            if (newest > double.NegativeInfinity) { Learn(newest - localTime); newest = double.NegativeInfinity; }
            if (!Started) return;

            double wanted = SnapshotGap + 0.008 + jitter * 2.6 + (loss > 0.01 ? 0.03 : 0);
            wanted = Math.Clamp(wanted, MinDelay, MaxDelay);
            delay += (wanted - delay) * Math.Min(1, dt * (wanted > delay ? 1.5 : 0.25));

            double target = localTime + offset - delay, error = target - (RenderTime + dt);
            if (error > AsleepFor) { RenderTime = target; return; }
            double hurry = Math.Abs(error) < 0.002 ? 0 : Math.Abs(error) < 0.1 ? Math.Clamp(error, -0.05, 0.05) : Math.Clamp(error * 2, -0.6, 0.6);
            RenderTime += dt * (1 + hurry);
        }

        void Learn(double sample)
        {
            if (!Started)
            {
                Started = true; offset = sample; samples = 1; RenderTime = double.NegativeInfinity;
                return; // Advance goes on to skip straight to the right moment
            }
            double late = offset - sample;
            if (late < -AsleepFor || late > AsleepFor && ++strange >= 3)
            {
                // Nothing arrives before it was sent, so far too early means that this side was asleep. Far too late can be an
                // accident once; when it keeps up, the other side was.
                offset = sample; samples = 1; strange = 0;
                return;
            }
            if (late > AsleepFor) return;
            strange = 0;
            offset += (sample - offset) * Math.Max(0.04, 1.0 / ++samples);
            // Growing jitter is believed quickly, calm slowly.
            double off = Math.Abs(late);
            jitter += (off - jitter) * (off > jitter ? 0.08 : 0.03);
        }
    }
}
