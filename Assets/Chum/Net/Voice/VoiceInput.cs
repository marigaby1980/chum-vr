using System;

namespace Chum.Net
{
    /// <summary>
    /// From raw microphone samples to encoded frames: takes out rumble, learns how loud this person normally talks on this
    /// microphone and evens that out (a whisper stays a whisper, a scream a scream), and only lets speech through.
    /// Emits exactly one frame per 20 ms of sound, an empty one while there is nothing to say.
    /// </summary>
    public sealed class VoiceInput
    {
        public delegate void FrameHandler(ReadOnlySpan<byte> opus, float loudness);

        const int N = VoiceFormat.MicFrame;
        const int HangOver = 18;                // frames the gate stays open after the last loud one, so words keep their ends
        const float OpenAbove = 10, StayAbove = 5, Faintest = -62;

        readonly Resampler toCodec;
        readonly VoiceEncoder encoder;
        readonly FrameHandler emit;
        readonly float[] frame = new float[N];
        readonly byte[] packet = new byte[VoiceFormat.MaxBytes];
        float[] resampled = new float[4096];
        int filled, open, heard;
        Svf rumble, hiss;
        float floor = -60, normal = -34, gain = 1;
        bool wasOpen;

        public bool Muted { get; set; }
        public bool PushToTalk { get; set; }
        public bool TalkHeld { get; set; }
        /// <summary>The wearer's own wish on top of what is learned: 2 makes them twice as loud to others. Monsters are not fooled by it.</summary>
        public float Gain { get; set; } = 1;
        /// <summary>0..1 how loud the wearer is, also while nothing is sent. Same scale as everywhere, see VoiceFormat.Loudness.</summary>
        public float Loudness { get; private set; }
        public bool Talking { get; private set; }
        /// <summary>How loud this person talks when they just talk, in dB below full scale, as learned so far.</summary>
        public float NormalDb => normal;
        /// <summary>Level (RMS) of the other players' voices in the wearer's ears. What the microphone picks up of them must not open the gate.</summary>
        public float Overheard { get; set; }

        public VoiceInput(int microphoneRate, FrameHandler emit, int effort = 3)
        {
            this.emit = emit;
            encoder = new VoiceEncoder(effort);
            toCodec = microphoneRate == VoiceFormat.MicRate ? null : new Resampler(microphoneRate, VoiceFormat.MicRate);
            rumble.Set(85, 0.7f, VoiceFormat.MicRate); hiss.Set(1500, 0.7f, VoiceFormat.MicRate);
        }

        public void Push(ReadOnlySpan<float> samples)
        {
            if (toCodec != null)
            {
                int most = toCodec.Most(samples.Length);
                if (resampled.Length < most) resampled = new float[most];
                int n = toCodec.Run(samples, resampled);
                samples = new ReadOnlySpan<float>(resampled, 0, n);
            }
            foreach (float x in samples)
            {
                frame[filled++] = float.IsNaN(x) ? 0 : x;
                if (filled == N) { filled = 0; Finish(); }
            }
        }

        void Finish()
        {
            float energy = 0, bright = 0;
            for (int i = 0; i < N; i++)
            {
                float x = rumble.High(frame[i]), high = hiss.High(x);
                frame[i] = x; energy += x * x; bright += high * high;
            }
            float rms = MathF.Sqrt(energy / N), db = Loud.ToDb(rms);
            // Consonants are weak but bright, wind and handling noise the other way round: listen for both.
            float ear = Loud.ToDb(MathF.Sqrt((energy + 3 * bright) / N));

            // The background is whatever the level keeps falling back to.
            floor += ear < floor ? (ear - floor) * 0.3f : open > 0 ? 0.004f : 0.04f;
            floor = Math.Clamp(floor, -80, -30);
            float bar = Math.Max(Math.Max(floor + (open > 0 ? StayAbove : OpenAbove), Faintest), Loud.ToDb(Overheard) - 22);
            bool speech = ear > bar;
            if (speech) open = HangOver; else if (open > 0) open--;

            if (speech && db > floor + 6)
            {
                // A running median: half of all speech is louder than this. Quick at first, then slower than anybody can keep screaming.
                float pace = heard < 200 ? 0.25f : 0.006f;
                normal = Math.Clamp(normal + (db > normal ? pace : -pace), -54, -6);
                heard++;
            }
            float want = VoiceFormat.NormalRms / Loud.Db(normal), was = gain;
            want = Math.Clamp(want, 0.15f, 16f);
            gain += (want - gain) * 0.1f;
            Loudness += ((ear > bar ? VoiceFormat.Loudness(rms * gain) : 0) - Loudness) * 0.6f;

            bool send = !Muted && (PushToTalk ? TalkHeld : open > 0);
            Talking = send;
            if (!send && !wasOpen) { emit(default, 0); return; }
            // Opening takes 3 ms and closing one frame; that last frame also leaves the listeners' codec with silence to go on from.
            float from = wasOpen ? 1 : 0, to = send ? 1 : 0, ramp = send ? 72f : N;
            for (int i = 0; i < N; i++)
            {
                float fade = from == to ? 1 : to + (from - to) * Math.Max(0, 1 - i / ramp);
                frame[i] = Loud.Limit(frame[i] * Gain * (was + (gain - was) * i / N)) * fade;
            }
            wasOpen = send;
            int size = encoder.Encode(frame, packet);
            emit(new ReadOnlySpan<byte>(packet, 0, size), Muted ? 0 : VoiceFormat.Loudness(rms * gain) * to);
        }
    }
}
