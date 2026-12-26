using System;

namespace Chum.Net
{
    /// <summary>What is done to a voice on its way to the listener. Several at once is normal: most people die under water.</summary>
    [Flags]
    public enum VoiceTone : byte { Clear = 0, Underwater = 1, MouthUnderwater = 2, Dying = 4, Conch = 8 }

    /// <summary>Air escaping from a mouth: each bubble is a short sine that rises as it nears the surface. Made only while there is a voice to push it out.</summary>
    struct Bubbles
    {
        struct Bubble { public float Phase, Hz, Rise, Level, Fade; }
        readonly Bubble[] all;
        readonly float rate;
        Dice dice;

        public Bubbles(float sampleRate, uint seed) { all = new Bubble[10]; rate = sampleRate; dice = new Dice(seed); }

        /// <summary>Adds count samples' worth to into. voice is the level driving it.</summary>
        public void Add(Span<float> into, float voice, float perSecond)
        {
            if (voice > 0.002f && dice.Next() < perSecond * into.Length / rate)
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].Level > 0.0005f) continue;
                    float hz = 220 * MathF.Pow(4.5f, dice.Next()), seconds = dice.Between(0.018f, 0.07f);
                    all[i] = new Bubble { Hz = hz, Rise = MathF.Pow(1.7f, 1 / (seconds * rate)), Fade = MathF.Exp(-2.5f / (seconds * rate)), Level = voice * dice.Between(0.4f, 1.3f) };
                    break;
                }
            for (int i = 0; i < all.Length; i++)
            {
                var b = all[i];
                if (b.Level <= 0.0005f) continue;
                for (int k = 0; k < into.Length; k++)
                {
                    into[k] += MathF.Sin(b.Phase) * b.Level;
                    b.Phase += b.Hz * 2 * MathF.PI / rate; b.Hz *= b.Rise; b.Level *= b.Fade;
                }
                b.Phase %= 2 * MathF.PI;
                all[i] = b;
            }
        }
    }

    /// <summary>Talking through a throat that is filling up: the pitch lurches, the voice breaks into wet pops, and little gets out above the gargling.</summary>
    struct Gurgle
    {
        readonly float[] line;
        readonly float rate;
        int head;
        float wander, wanderTo, pop, popTo, popHz, wet;
        Svf throat, dull;
        Dice dice;

        public Gurgle(float sampleRate, uint seed) : this()
        {
            line = new float[2048]; rate = sampleRate; dice = new Dice(seed); popHz = 14;
            dull.Set(1500, 0.8f, rate); throat.Set(500, 5, rate);
        }

        public void Run(Span<float> x, float target)
        {
            if (target <= 0 && wet < 0.001f) return;
            if (dice.Next() < 9f * x.Length / rate) wanderTo = dice.Next();
            if (dice.Next() < popHz * 2 * x.Length / rate) { popTo = popTo > 0.5f ? dice.Between(0, 0.12f) : dice.Between(0.7f, 1.5f); popHz = dice.Between(9, 24); throat.Set(dice.Between(260, 950), 6, rate); }
            for (int i = 0; i < x.Length; i++)
            {
                wet += (target - wet) * 0.0004f;
                wander += (wanderTo - wander) * 0.0006f;
                pop += (popTo - pop) * 0.004f;
                line[head = (head + 1) & 2047] = x[i];
                float back = 40 + wander * 900;             // a delay that keeps changing bends the pitch
                int k = (int)back; float t = back - k;
                float bent = line[(head - k) & 2047] * (1 - t) + line[(head - k - 1) & 2047] * t;
                float voice = dull.Low(bent);
                throat.Low(bent * pop);
                float y = MathF.Tanh((voice * pop * 0.75f + throat.Band * 1.7f) * 2.2f) * 0.6f;
                x[i] += (y - x[i]) * wet;
            }
        }
    }

    /// <summary>A voice blown through a conch: hollow, brassy, with a slow echo off the water behind it.</summary>
    struct Horn
    {
        readonly float[] line;
        readonly float rate;
        int head;
        float wet;
        Svf bell, mouth, bright, echo;

        public Horn(float sampleRate) : this()
        {
            rate = sampleRate; line = new float[(int)(sampleRate * 0.42f)];
            bell.Set(410, 3.2f, rate); mouth.Set(980, 3.5f, rate); bright.Set(2300, 3, rate); echo.Set(900, 0.7f, rate);
        }

        public void Run(Span<float> x, float target)
        {
            if (target <= 0 && wet < 0.001f) return;
            for (int i = 0; i < x.Length; i++)
            {
                wet += (target - wet) * 0.0006f;
                bell.Low(x[i]); mouth.Low(x[i]); bright.Low(x[i]);
                float horn = MathF.Tanh((bell.Band * 1.5f + mouth.Band * 1.4f + bright.Band) * 2.6f) * 0.55f;
                if (++head >= line.Length) head = 0;
                float back = line[head];
                line[head] = echo.Low(horn * 0.5f + back * 0.45f);
                x[i] += (horn + back * 0.6f - x[i]) * wet;
            }
        }
    }
}
