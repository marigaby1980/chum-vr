using System;

namespace Chum.Net
{
    /// <summary>
    /// One person's voice as it leaves their mouth: frames go in whenever they arrive, samples come out at whatever pace the
    /// loudspeakers run. Playing is sped up or slowed down by a few percent to stay as close behind as the connection allows.
    /// </summary>
    public sealed class VoiceStream
    {
        const int Frame = VoiceFormat.SpeakerFrame, Before = 3; // samples of the previous frame kept for interpolating across the seam
        const double LookEvery = 0.005;

        public readonly JitterBuffer Jitter = new JitterBuffer();
        readonly VoiceDecoder decoder = new VoiceDecoder();
        readonly float[] pcm = new float[Before + Frame];
        readonly byte[] packet = new byte[VoiceFormat.MaxBytes];
        readonly double step;
        double at = Frame, behind;
        bool quiet = true;
        int guesses, skipped;
        float level;

        /// <summary>0..1 how loud the voice is right now, on the scale of VoiceFormat.Loudness.</summary>
        public float Loudness { get; private set; }
        /// <summary>How fast it plays compared to how fast it was spoken.</summary>
        public double Rate { get; private set; } = 1;

        public VoiceStream(int outputRate) { step = VoiceFormat.SpeakerRate / (double)outputRate; }

        /// <summary>Fills into and returns true, or returns false (into untouched) when there is nothing but silence.</summary>
        public bool Read(Span<float> into, double now)
        {
            bool any = false;
            double perSample = VoiceFormat.FrameSeconds / Frame * step;
            int look = Math.Max(1, (int)(LookEvery / perSample));
            float energy = 0;
            for (int i = 0; i < into.Length; i++)
            {
                if (at >= Frame && !(quiet && i % look != 0)) Refill(now + i * perSample);
                if (at >= Frame) { if (any) into[i] = 0; continue; }
                if (!any) { any = true; into.Slice(0, i).Clear(); }
                int k = (int)at;
                float t = (float)(at - k), a = pcm[k], b = pcm[k + 1], c = pcm[k + 2], d = pcm[k + 3];
                float y = b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
                into[i] = y; energy += y * y;
                at += step * Rate;
            }
            float rms = MathF.Sqrt(energy / Math.Max(1, into.Length)), seconds = (float)(into.Length * perSample);
            level += (rms - level) * (1 - MathF.Exp(-seconds / (rms > level ? 0.015f : 0.07f)));
            Loudness = level < 0.001f ? 0 : VoiceFormat.Loudness(level);
            return any;
        }

        void Refill(double now)
        {
            var what = Jitter.Next(now, packet, out int size);
            if (what == JitterBuffer.Step.Quiet)
            {
                if (!quiet) { quiet = true; Array.Clear(pcm, 0, pcm.Length); behind = 0; Rate = 1; }
                at = Frame;
                return;
            }
            if (quiet) at = 0; else at -= Frame;
            Array.Copy(pcm, Frame, pcm, 0, Before);
            var fresh = new Span<float>(pcm, Before, Frame);
            float from = 1, to = 1;
            switch (what)
            {
                case JitterBuffer.Step.Play: decoder.Play(new ReadOnlySpan<byte>(packet, 0, size), fresh); guesses = 0; break;
                case JitterBuffer.Step.Recover: decoder.Recover(new ReadOnlySpan<byte>(packet, 0, size), fresh); guesses = 0; break;
                default:
                    decoder.Conceal(fresh);
                    from = Fade(guesses); to = Fade(++guesses);
                    break;
            }
            if (quiet || Jitter.Skipped != skipped) { from = 0; skipped = Jitter.Skipped; }
            if (from != to) for (int i = 0; i < Frame; i++) fresh[i] *= to + (from - to) * Math.Max(0, 1 - i / (from == 0 ? 144f : Frame)); // 3 ms in, 20 ms out
            quiet = false;

            behind += (Jitter.Behind - behind) * 0.08;      // about a quarter of a second, so the pitch never flutters
            Rate = 1 + Math.Clamp(behind * 0.35, -0.02, 0.05);
        }

        static float Fade(int guesses) => guesses switch { 0 => 1, 1 => 0.85f, 2 => 0.55f, 3 => 0.25f, 4 => 0.08f, _ => 0 };
    }
}
