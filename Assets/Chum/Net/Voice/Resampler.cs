using System;

namespace Chum.Net
{
    /// <summary>Changes the sample rate of a stream by any fixed ratio, with a windowed sinc so that nothing above the new limit folds back into the voice.</summary>
    public sealed class Resampler
    {
        const int Phases = 64;
        readonly double step;
        readonly int half;
        readonly float[] kernel;        // (Phases + 1) rows of 2 * half taps
        float[] history = new float[4096];
        int filled;
        double at;

        public Resampler(int from, int to)
        {
            step = from / (double)to;
            double cut = Math.Min(1, 1 / step) * 0.94;
            half = (int)Math.Ceiling(12 / cut);
            kernel = new float[(Phases + 1) * 2 * half];
            for (int p = 0; p <= Phases; p++)
            {
                double sum = 0;
                int row = p * 2 * half;
                for (int k = 0; k < 2 * half; k++)
                {
                    double x = k - half + 1 - p / (double)Phases, w = Math.Abs(x) >= half ? 0 : 0.42 + 0.5 * Math.Cos(Math.PI * x / half) + 0.08 * Math.Cos(2 * Math.PI * x / half);
                    double y = Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * x * cut) / (Math.PI * x);
                    kernel[row + k] = (float)(y * w); sum += y * w;
                }
                for (int k = 0; k < 2 * half; k++) kernel[row + k] /= (float)sum;
            }
            filled = half; // starts with silence
        }

        /// <summary>The most samples Run can produce for this many.</summary>
        public int Most(int input) => (int)((input + 1) / step) + 2;

        /// <summary>Returns how many samples were written to output, which needs room for Most(input.Length).</summary>
        public int Run(ReadOnlySpan<float> input, Span<float> output)
        {
            if (history.Length < filled + input.Length) Array.Resize(ref history, (filled + input.Length) * 2);
            input.CopyTo(new Span<float>(history, filled, input.Length));
            filled += input.Length;
            int n = 0, width = 2 * half;
            while ((int)at + width <= filled)
            {
                int first = (int)at;
                double phase = (at - first) * Phases;
                int p = (int)phase;
                float t = (float)(phase - p), a = 0, b = 0;
                int row = p * width, following = row + width;
                for (int k = 0; k < width; k++) { float x = history[first + k]; a += x * kernel[row + k]; b += x * kernel[following + k]; }
                output[n++] = a + (b - a) * t;
                at += step;
            }
            int used = Math.Min((int)at, filled);
            Array.Copy(history, used, history, 0, filled - used);
            filled -= used; at -= used;
            return n;
        }
    }
}
