using System;
using System.Numerics;
using System.Threading;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>
    /// Everybody else's voices, from encoded frames to what reaches each ear: who stands where decides level, direction (which
    /// ear hears it first and brighter), how dull it gets with distance and what the water does to it. The game thread puts
    /// things in, the audio thread calls Render; times on both must come from the same clock.
    /// </summary>
    public sealed class VoiceMixer
    {
        const int Part = 32;                    // samples between updates of everything that glides
        const float HeadRadius = 0.0875f, SoundInAir = 343, SoundInWater = 1480;

        sealed class Speaker
        {
            public byte Id;
            public VoiceStream Stream;
            // Set by the game thread, copied under the lock.
            public Vector3 Mouth; public VoiceTone Tone; public float Volume = 1;
            // The audio thread's own.
            public Vector3 At; public VoiceTone How; public float Loud;
            public bool Fresh = true;
            public float Dullness, GainL, GainR, ShadeL, ShadeR, LagL, LagR, Level;
            public Svf Air, Water; public OnePole Left, Right;
            public readonly float[] Line = new float[256];
            public int Head, Tail;              // Tail: samples of effect still to come after the voice stopped
            public Bubbles Bubbles; public Gurgle Gurgle; public Horn Horn;
        }

        readonly object gate = new object();
        readonly int rate;
        readonly float glide;
        volatile Speaker[] speakers = Array.Empty<Speaker>();
        Vector3 ears; Quaternion facing = Quaternion.Identity; bool earsUnderwater;
        float[] voice = new float[1024];
        float heard;
        uint seed;

        /// <summary>0..2, all voices.</summary>
        public float Volume { get; set; } = 1;
        /// <summary>Level (RMS) of everything rendered lately, for keeping it out of the microphone.</summary>
        public float Level => heard;
        public int SampleRate => rate;

        public VoiceMixer(int sampleRate) { rate = sampleRate; glide = 1 - MathF.Exp(-Part / (0.03f * sampleRate)); }

        /// <summary>Loudness of a voice at this distance, 0..1: whole up to arm's length, then as in the open air, then gone.</summary>
        public static float RollOff(float metres, bool conch)
        {
            float full = conch ? 8 : Tuning.VoiceFullRange, silent = conch ? Tuning.ConchRange : Tuning.VoiceRange;
            if (metres <= full) return 1;
            if (metres >= silent) return 0;
            float x = (metres - full) / (silent - full);
            return MathF.Pow(full / metres, conch ? 0.6f : 1) * (1 - x * x);
        }

        // ------------------------------------------------------------------ the game thread

        Speaker Find(byte id)
        {
            var all = speakers;
            for (int i = 0; i < all.Length; i++) if (all[i].Id == id) return all[i];
            return null;
        }

        /// <summary>Where this person's mouth is and what is in the way. Creates the speaker the first time.</summary>
        public void Place(byte id, Vector3 mouth, VoiceTone tone, float volume = 1)
        {
            var s = Find(id);
            if (s == null)
            {
                s = new Speaker { Id = id, Stream = new VoiceStream(rate), Bubbles = new Bubbles(rate, ++seed), Gurgle = new Gurgle(rate, ++seed + 77), Horn = new Horn(rate) };
                var more = new Speaker[speakers.Length + 1];
                speakers.CopyTo(more, 0); more[more.Length - 1] = s;
                speakers = more;
            }
            lock (gate) { s.Mouth = mouth; s.Tone = tone; s.Volume = volume; }
        }

        public void Remove(byte id) { if (Find(id) != null) speakers = Array.FindAll(speakers, s => s.Id != id); }
        public void Clear() => speakers = Array.Empty<Speaker>();

        public void Listen(Vector3 ears, Quaternion facing, bool underwater) { lock (gate) { this.ears = ears; this.facing = facing; earsUnderwater = underwater; } }

        /// <summary>One frame from the network. Ignored for somebody who was never placed.</summary>
        public void Hear(byte id, ushort number, ReadOnlySpan<byte> opus, double now) => Find(id)?.Stream.Jitter.Put(number, opus, now);

        /// <summary>0..1 how loud this person is at this moment, before distance.</summary>
        public float Loudness(byte id) => Find(id)?.Stream.Loudness ?? 0;
        public JitterBuffer Jitter(byte id) => Find(id)?.Stream.Jitter;

        // ------------------------------------------------------------------ the audio thread

        /// <summary>Fills an interleaved buffer: left, right, silence on any further channels. One channel gets the sum.</summary>
        public void Render(Span<float> into, int channels, double now)
        {
            into.Clear();
            int count = into.Length / Math.Max(1, channels);
            if (voice.Length < count) voice = new float[count];
            var all = speakers;
            Vector3 here; Quaternion head; bool deaf;
            lock (gate)
            {
                here = ears; head = facing; deaf = earsUnderwater;
                for (int i = 0; i < all.Length; i++) { all[i].At = all[i].Mouth; all[i].How = all[i].Tone; all[i].Loud = all[i].Volume; }
            }
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                bool talking = s.Stream.Read(new Span<float>(voice, 0, count), now);
                if (talking) s.Tail = (int)(rate * ((s.How & VoiceTone.Conch) != 0 ? 1.8f : 0.4f));
                else if (s.Tail > 0) { s.Tail -= count; Array.Clear(voice, 0, count); }
                else { s.Fresh = true; continue; }
                Mix(s, count, into, channels, here, head, deaf);
            }
            float energy = 0;
            for (int i = 0; i < into.Length; i++) { float x = into[i] = Loud.Limit(into[i] * Volume); energy += x * x; }
            float rms = MathF.Sqrt(energy / Math.Max(1, into.Length));
            Volatile.Write(ref heard, heard + (rms - heard) * (rms > heard ? 0.6f : 0.15f));
        }

        void Mix(Speaker s, int count, Span<float> into, int channels, Vector3 here, Quaternion head, bool deaf)
        {
            Vector3 to = s.At - here;
            float distance = to.Length();
            bool conch = (s.How & VoiceTone.Conch) != 0, wet = deaf || (s.How & (VoiceTone.Underwater | VoiceTone.MouthUnderwater)) != 0, mouthWet = (s.How & VoiceTone.MouthUnderwater) != 0;
            float side = 0, ahead = 1;
            if (distance > 0.05f)
            {
                var local = Vector3.Transform(to / distance, Quaternion.Conjugate(head));
                float near = Math.Min(1, distance / 0.35f);     // right at the head there is no telling where it comes from
                side = local.X * near; ahead = local.Z;
            }
            float gain = RollOff(distance, conch) * s.Loud * (conch ? 1.4f : 1);
            // The far ear lies in the shadow of the head; water carries sound straight through it, which is why nobody can tell where a voice down there comes from.
            float shadow = deaf ? 0.25f : 1;
            float gainL = gain * Loud.Db((side > 0 ? -5.5f : -1.5f) * side * shadow), gainR = gain * Loud.Db((side < 0 ? 5.5f : 1.5f) * side * shadow);
            float shadeL = side > 0 ? side * shadow : 0, shadeR = side < 0 ? -side * shadow : 0;
            float across = HeadRadius / (deaf ? SoundInWater : SoundInAir) * rate;
            float lagL = across * (1 + (side > 0 ? MathF.Asin(Math.Min(1, side)) : side)), lagR = across * (1 + (side < 0 ? MathF.Asin(Math.Min(1, -side)) : -side));
            // Air eats the highs, ears face forward, water swallows nearly everything.
            float dull = 15000 * MathF.Pow(0.22f, Math.Min(1, distance / (conch ? 160 : 30))) * (1 - 0.35f * Math.Max(0, -ahead));
            if (wet) dull = 620;
            float dullness = MathF.Log(dull);

            if (s.Fresh) { s.Fresh = false; s.Dullness = dullness; s.GainL = gainL; s.GainR = gainR; s.ShadeL = shadeL; s.ShadeR = shadeR; s.LagL = lagL; s.LagR = lagR; }
            for (int from = 0; from < count; from += Part)
            {
                int n = Math.Min(Part, count - from);
                var x = new Span<float>(voice, from, n);
                float energy = 0;
                for (int i = 0; i < n; i++) energy += x[i] * x[i];
                s.Level += (MathF.Sqrt(energy / n) - s.Level) * 0.05f;

                s.Horn.Run(x, conch ? 1 : 0);
                s.Gurgle.Run(x, (s.How & VoiceTone.Dying) != 0 ? 1 : 0);

                s.Dullness += (dullness - s.Dullness) * glide;
                float cut = MathF.Exp(s.Dullness);
                s.Air.Set(cut, 0.75f, rate); s.Water.Set(Math.Min(cut * 1.6f, 16000), 0.8f, rate);
                for (int i = 0; i < n; i++) x[i] = s.Water.Low(s.Air.Low(x[i]));
                if (wet) s.Bubbles.Add(x, s.Level, mouthWet ? 34 : 13);

                s.ShadeL += (shadeL - s.ShadeL) * glide; s.ShadeR += (shadeR - s.ShadeR) * glide;
                s.Left.Set(18000 * MathF.Pow(0.13f, s.ShadeL), rate); s.Right.Set(18000 * MathF.Pow(0.13f, s.ShadeR), rate);
                float gl = s.GainL, gr = s.GainR, ll = s.LagL, lr = s.LagR;
                s.GainL += (gainL - gl) * glide; s.GainR += (gainR - gr) * glide; s.LagL += (lagL - ll) * glide; s.LagR += (lagR - lr) * glide;
                float dgl = (s.GainL - gl) / Part, dgr = (s.GainR - gr) / Part, dll = (s.LagL - ll) / Part, dlr = (s.LagR - lr) / Part;
                for (int i = 0; i < n; i++)
                {
                    s.Line[s.Head = (s.Head + 1) & 255] = x[i];
                    float left = s.Left.Low(At(s, ll)) * gl, right = s.Right.Low(At(s, lr)) * gr;
                    gl += dgl; gr += dgr; ll += dll; lr += dlr;
                    int o = (from + i) * channels;
                    if (channels == 1) into[o] += (left + right) * 0.5f; else { into[o] += left; into[o + 1] += right; }
                }
            }
        }

        static float At(Speaker s, float lag)
        {
            int k = (int)lag; float t = lag - k;
            return s.Line[(s.Head - k) & 255] * (1 - t) + s.Line[(s.Head - k - 1) & 255] * t;
        }
    }
}
