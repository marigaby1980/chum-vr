using System;

namespace Chum.Net
{
    /// <summary>
    /// Puts one speaker's frames back in order and says, every 20 ms, what to play. It waits just as long as this connection
    /// has lately needed for nearly every frame to arrive in time, so a calm connection is quick and a rough one stays whole.
    /// Frame numbers count time, pauses included (see IClientSession.SendVoice), so every frame tells when it ought to be heard.
    /// Frames may be put in on one thread and taken out on another.
    /// </summary>
    public sealed class JitterBuffer
    {
        public enum Step : byte
        {
            Quiet,      // nobody is talking
            Play,       // the frame that comes next
            Recover,    // it is lost, but the one after it is here and has a copy
            Conceal,    // it is lost or late: make something up
        }

        public const double MinDelay = 0.03, MaxDelay = 0.25, FirstDelay = 0.06;
        const double Frame = VoiceFormat.FrameSeconds;
        const int Slots = 64, Lately = 128, Allowed = 4;    // of the last 128 frames up to three may come too late; the codec covers for those
        const int MaxMadeUp = 5;                            // 100 ms of guessing, faded out; after that it is a pause
        const double TooFarBehind = 0.3;                    // old words are worth less than words in time

        readonly byte[][] data = new byte[Slots][];
        readonly int[] length = new int[Slots];
        readonly long[] held = new long[Slots];             // which frame sits in the slot, -1 for none
        readonly double[] transit = new double[Lately];     // arrival time minus the time the frame number stands for
        int learned;
        long newest = -1, next = long.MinValue;
        double fastest;
        bool running;
        int madeUp;

        /// <summary>Seconds between the arrival of the quickest frames and when they are heard.</summary>
        public double Delay { get; private set; } = FirstDelay;
        /// <summary>How much later than planned the last frame was taken out. Play a little faster while positive.</summary>
        public double Behind { get; private set; }
        public int Played { get; private set; }
        public int Recovered { get; private set; }
        public int Concealed { get; private set; }
        public int Late { get; private set; }
        public int Skipped { get; private set; }

        public JitterBuffer() { for (int i = 0; i < Slots; i++) { data[i] = new byte[VoiceFormat.MaxBytes]; held[i] = -1; } }

        double Due(long frame) => fastest + frame * Frame + Delay;

        public void Put(ushort number, ReadOnlySpan<byte> opus, double now)
        {
            if (opus.Length == 0 || opus.Length > VoiceFormat.MaxBytes) return;
            lock (data)
            {
                long frame = newest < 0 ? number + 0x10000L : newest + (short)(ushort)(number - (ushort)newest);
                double t = now - frame * Frame;
                if (newest < 0 || Math.Abs(t - fastest) > 1.5) { StartOver(); frame = number + 0x10000L; t = now - frame * Frame; } // the other side was paused, or has joined again
                if (frame > newest) newest = frame;
                Learn(t);
                if (frame < next) { Late++; return; }
                int i = (int)(frame % Slots);
                if (held[i] >= frame) return;               // a second copy, or older than anything still wanted
                opus.CopyTo(data[i]); length[i] = opus.Length; held[i] = frame;
            }
        }

        void StartOver()
        {
            newest = -1; next = long.MinValue; running = false; learned = 0; Delay = FirstDelay;
            for (int i = 0; i < Slots; i++) held[i] = -1;
        }

        void Learn(double t)
        {
            transit[learned++ % Lately] = t;
            int n = Math.Min(learned, Lately);
            Span<double> slow = stackalloc double[Allowed];
            slow.Fill(double.MinValue);
            fastest = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                double x = transit[i];
                if (x < fastest) fastest = x;
                if (x <= slow[Allowed - 1]) continue;
                int k = Allowed - 1;
                while (k > 0 && slow[k - 1] < x) { slow[k] = slow[k - 1]; k--; }
                slow[k] = x;
            }
            double worst = n < Allowed ? slow[0] : slow[Allowed - 1];
            Delay = Math.Clamp(worst - fastest + 0.012, n < 25 ? FirstDelay : MinDelay, MaxDelay);
        }

        /// <summary>The next 20 ms. into gets the frame to decode (for Recover: the one after the lost one).</summary>
        public Step Next(double now, Span<byte> into, out int size)
        {
            size = 0;
            lock (data)
            {
                if (!running)
                {
                    long first = Oldest();
                    if (first < 0 || now < Due(first)) return Step.Quiet;
                    next = first; running = true; madeUp = 0;
                }
                Behind = now - Due(next);
                if (Behind > TooFarBehind)
                {
                    long jump = Math.Min(newest, next + (long)((Behind - 0.1) / Frame));
                    if (jump > next) { Skipped += (int)(jump - next); next = jump; Behind = now - Due(next); }
                }
                if (Take(next, into, out size)) { next++; madeUp = 0; Played++; return Step.Play; }
                if (Take(next + 1, into, out size)) { next++; madeUp++; Recovered++; return Step.Recover; }
                if (++madeUp > MaxMadeUp) { running = false; return Step.Quiet; }
                // With later frames here this one is lost: go on without it. With none it may just be slow: hold the line for it.
                if (newest > next) next++;
                Concealed++;
                return Step.Conceal;
            }
        }

        long Oldest()
        {
            long first = -1;
            for (int i = 0; i < Slots; i++) if (held[i] >= next && held[i] >= 0 && (first < 0 || held[i] < first)) first = held[i];
            return first;
        }

        bool Take(long frame, Span<byte> into, out int size)
        {
            int i = (int)(frame % Slots);
            size = 0;
            if (held[i] != frame) return false;
            size = length[i];
            new ReadOnlySpan<byte>(data[i], 0, size).CopyTo(into);
            return true;
        }
    }
}
