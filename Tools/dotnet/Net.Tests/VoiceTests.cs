using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Net;
using Xunit;
using Xunit.Abstractions;

/// <summary>The whole voice chain with real speech and the real codec: microphone samples in, what reaches the ears out, over any kind of line.</summary>
public class VoiceTests
{
    readonly ITestOutputHelper print;
    public VoiceTests(ITestOutputHelper print) { this.print = print; }

    const int Out = 48000;
    static readonly int SpeechRate;
    static readonly float[] speech;
    static VoiceTests() { speech = Load(out SpeechRate); }

    static float[] Load(out int rate)
    {
        var b = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "speech.wav"));
        rate = BitConverter.ToInt32(b, 24);
        int at = 12;
        while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4);
        var x = new float[BitConverter.ToInt32(b, at + 4) / 2];
        for (int i = 0; i < x.Length; i++) x[i] = BitConverter.ToInt16(b, at + 8 + 2 * i) / 32768f;
        return x;
    }

    static float Rms(ReadOnlySpan<float> x) { double e = 0; foreach (float v in x) e += v * v; return (float)Math.Sqrt(e / Math.Max(1, x.Length)); }
    static float Db(float x) => 20 * MathF.Log10(Math.Max(x, 1e-7f));

    sealed class Line { public double Latency = 0.015, Jitter, Loss, Spike; public int Seed = 5; }

    sealed class Heard
    {
        public float[] Left, Right, Mono, Spoken;   // Spoken: the microphone signal at the output rate, for comparing
        public JitterBuffer Buffer; public double LatencyMs; public int Frames, Sent; public List<float> Loudness = new List<float>();
        public float LevelDb => Db(Rms(Mono));
    }

    /// <summary>One person talks for the length of the speech sample, another listens. Audio is rendered in blocks of 1024, as a headset does.</summary>
    static Heard Talk(Line line = null, Vector3 mouth = default, VoiceTone tone = VoiceTone.Clear, bool earsUnder = false, float micGain = 1, int block = 1024, float[] sound = null, Action<byte[]> meddle = null)
    {
        line ??= new Line(); sound ??= speech;
        if (mouth == default) mouth = new Vector3(0, 0, 1);
        var dice = new Random(line.Seed);
        var h = new Heard();
        var mixer = new VoiceMixer(Out);
        mixer.Place(1, mouth, tone); mixer.Listen(Vector3.Zero, Quaternion.Identity, earsUnder);
        var road = new List<(double at, ushort seq, byte[] data)>();
        double now = 0; ushort seq = 0;
        var input = new VoiceInput(SpeechRate, (opus, loud) =>
        {
            seq++; h.Frames++;
            if (opus.Length == 0) return;
            h.Sent++; h.Loudness.Add(loud);
            if (dice.NextDouble() < line.Loss) return;
            double late = line.Latency + dice.NextDouble() * line.Jitter + (now % 3 is > 1 and < 1.02 ? line.Spike : 0);
            var copy = opus.ToArray(); meddle?.Invoke(copy);
            road.Add((now + late, seq, copy));
        });
        int chunk = SpeechRate / 100, blocks = 0, micAt = 0, total = (int)((sound.Length / (double)SpeechRate + 0.8) * Out);
        var left = new List<float>(); var right = new List<float>(); var buffer = new float[block * 2];
        double nextMic = 0.01, nextOut = 0;
        while (left.Count < total)
        {
            now = Math.Min(nextMic, nextOut);
            foreach (var p in road.Where(p => p.at <= now).OrderBy(p => p.at).ToList()) { mixer.Hear(1, p.seq, p.data, p.at); road.Remove(p); }
            if (nextMic <= nextOut)
            {
                nextMic += 0.01;
                var part = new float[chunk];
                for (int i = 0; i < chunk && micAt + i < sound.Length; i++) part[i] = Math.Clamp(sound[micAt + i] * micGain, -1, 1);
                micAt += chunk;
                input.Push(part);
            }
            else
            {
                nextOut = ++blocks * block / (double)Out;
                mixer.Render(buffer, 2, now);
                for (int i = 0; i < block; i++) { left.Add(buffer[2 * i]); right.Add(buffer[2 * i + 1]); }
            }
        }
        h.Left = left.ToArray(); h.Right = right.ToArray(); h.Mono = left.Zip(right, (a, b) => (a + b) / 2).ToArray(); h.Buffer = mixer.Jitter(1);
        var up = new Resampler(SpeechRate, Out); h.Spoken = new float[up.Most(sound.Length)];
        Array.Resize(ref h.Spoken, up.Run(sound, h.Spoken));
        h.LatencyMs = Lag(Envelope(h.Spoken), Envelope(h.Mono)) * 1.0;
        return h;
    }

    /// <summary>Energy per millisecond, to line up two versions of the same words.</summary>
    static float[] Envelope(float[] x) { int n = Out / 1000; var e = new float[x.Length / n]; for (int i = 0; i < e.Length; i++) e[i] = MathF.Sqrt(Rms(new ReadOnlySpan<float>(x, i * n, n))); return e; }

    static int Lag(float[] a, float[] b)
    {
        double best = -1; int at = 0;
        for (int lag = 0; lag < 700; lag++)
        {
            double ab = 0, bb = 1e-9;
            for (int i = 0; i < a.Length && i + lag < b.Length; i++) { ab += a[i] * b[i + lag]; bb += b[i + lag] * b[i + lag]; }
            double c = ab / Math.Sqrt(bb);
            if (c > best) { best = c; at = lag; }
        }
        return at;
    }

    /// <summary>Share of the spoken time (20 ms pieces) that is missing in what was heard, compared to a perfect line. Allows for the two being up to 60 ms apart.</summary>
    static double Missing(Heard perfect, Heard real)
    {
        float[] a = Envelope(perfect.Mono), b = Envelope(real.Mono);
        int shift = (int)(real.LatencyMs - perfect.LatencyMs), said = 0, missing = 0;
        for (int i = 0; i + 20 < a.Length; i += 20)
        {
            float want = a.Skip(i).Take(20).Average();
            if (want < 0.12f) continue;
            said++;
            float got = 0;
            for (int s = Math.Max(0, i + shift - 60); s <= i + shift + 60 && s + 20 < b.Length; s += 10) got = Math.Max(got, b.Skip(s).Take(20).Average());
            if (got < want * 0.35f) missing++;
        }
        return missing / (double)said;
    }

    [Fact]
    public void A_voice_arrives_quickly_and_whole()
    {
        var h = Talk();
        print.WriteLine($"mouth to ear {h.LatencyMs} ms (15 of it the line), waits {h.Buffer.Delay * 1000:F0} ms, played {h.Buffer.Played}, made up {h.Buffer.Concealed}, level {h.LevelDb:F1} dB");
        Assert.InRange(h.LatencyMs, 30, 110);
        Assert.Equal(h.Sent, h.Buffer.Played);
        Assert.InRange(h.LevelDb, -32, -16);
    }

    [Theory]
    [InlineData(0.00, 0.03, 0.00, 0.01, 170)]
    [InlineData(0.03, 0.03, 0.00, 0.02, 170)]
    [InlineData(0.10, 0.05, 0.00, 0.05, 220)]
    [InlineData(0.05, 0.03, 0.18, 0.05, 330)]    // Wi-Fi that stops for a fifth of a second every three
    [InlineData(0.20, 0.06, 0.00, 0.10, 240)]
    public void Loss_and_disorder_are_smoothed_over(double loss, double jitter, double spike, double mayMiss, double mayTake)
    {
        var calm = Talk();
        var h = Talk(new Line { Latency = 0.03, Loss = loss, Jitter = jitter, Spike = spike });
        double missing = Missing(calm, h);
        print.WriteLine($"loss {loss:P0} jitter {jitter * 1000:F0} ms spike {spike * 1000:F0}: mouth to ear {h.LatencyMs} ms, waits {h.Buffer.Delay * 1000:F0}, played {h.Buffer.Played}/{h.Sent}, recovered {h.Buffer.Recovered}, made up {h.Buffer.Concealed}, late {h.Buffer.Late}, skipped {h.Buffer.Skipped}, words missing {missing:P1}, level {h.LevelDb - calm.LevelDb:+0.0;-0.0} dB");
        Assert.True(missing <= mayMiss, $"{missing:P1} of the words are gone");
        Assert.InRange(h.LatencyMs, 40, mayTake);
        Assert.InRange(h.LevelDb - calm.LevelDb, -2, 1);
    }

    [Fact]
    public void It_fades_with_distance_as_promised()
    {
        float at1 = Talk(mouth: new Vector3(0, 0, 1)).LevelDb, before = 1;
        foreach (float d in new[] { 1f, 2.5f, 5, 10, 14, 20, 25, 27.5f })
        {
            float db = Talk(mouth: new Vector3(0, 0, d)).LevelDb - at1, plan = Db(VoiceMixer.RollOff(d, false));
            print.WriteLine($"{d,5} m: {db,6:F1} dB (roll-off alone {plan:F1})");
            Assert.True(db < before + 0.1f); before = db;
            Assert.InRange(db, plan - 5, plan + 0.5f);      // dullness takes a little more away
        }
        Assert.Equal(0, Rms(Talk(mouth: new Vector3(0, 0, 28.1f)).Mono));
        foreach (float d in new[] { 28f, 100, 200, 250, 261 })
            print.WriteLine($"conch {d} m: {Talk(mouth: new Vector3(0, 0, d), tone: VoiceTone.Conch).LevelDb - at1:F1} dB");
        Assert.InRange(Talk(mouth: new Vector3(0, 0, 200), tone: VoiceTone.Conch).LevelDb - at1, -32, -12);
        Assert.Equal(0, Rms(Talk(mouth: new Vector3(0, 0, 261), tone: VoiceTone.Conch).Mono));
    }

    [Fact]
    public void Ears_tell_left_from_right()
    {
        var h = Talk(mouth: new Vector3(3, 0, 0));
        float louder = Db(Rms(h.Right)) - Db(Rms(h.Left));
        var fine = new float[80];
        for (int lag = 0; lag < 80; lag++) for (int i = Out; i < Out * 4; i++) fine[lag] += h.Right[i] * h.Left[i + lag];
        int later = Array.IndexOf(fine, fine.Max());
        print.WriteLine($"from the right: right ear {louder:F1} dB louder and {later * 1000.0 / Out:F2} ms earlier");
        Assert.InRange(louder, 5, 14); Assert.InRange(later, 22, 50);
        var front = Talk(mouth: new Vector3(0, 0, 3));
        Assert.InRange(Db(Rms(front.Right)) - Db(Rms(front.Left)), -0.1f, 0.1f);
    }

    static float Above(float[] x, float hz) { var f = new Svf(); f.Set(hz, 0.7f, Out); var g = new Svf(); g.Set(hz, 0.7f, Out); return Rms(x.Select(v => g.High(f.High(v))).ToArray()); }

    [Fact]
    public void Water_swallows_the_words()
    {
        var dry = Talk();
        foreach (var (tone, ears, name) in new[] { (VoiceTone.Clear, true, "listener under"), (VoiceTone.Underwater | VoiceTone.MouthUnderwater, false, "speaker under"), (VoiceTone.Dying, false, "dying"), (VoiceTone.Conch, false, "conch") })
        {
            var wet = Talk(tone: tone, earsUnder: ears);
            float highs = Db(Above(wet.Mono, 2000)) - Db(Above(dry.Mono, 2000));
            print.WriteLine($"{name}: level {wet.LevelDb - dry.LevelDb:+0.0;-0.0} dB, above 2 kHz {highs:+0.0;-0.0} dB, peak {wet.Mono.Max(Math.Abs):F2}");
            if (tone != VoiceTone.Conch) { Assert.True(highs < (tone == VoiceTone.Dying ? -6 : -18)); Assert.InRange(wet.LevelDb - dry.LevelDb, -12, 4); }
            Assert.True(wet.Mono.Max(Math.Abs) < 1);
        }
    }

    [Fact]
    public void Normal_talking_counts_the_same_on_every_microphone_and_screaming_more()
    {
        var twice = speech.Concat(speech).ToArray();
        foreach (float gain in new[] { 0.06f, 0.25f, 1f, 3f })
        {
            var h = Talk(micGain: gain, sound: twice);
            var late = h.Loudness.Skip(h.Loudness.Count / 2).OrderBy(x => x).ToList();
            float normal = late[late.Count / 2];
            print.WriteLine($"microphone x{gain}: loudness {normal:F2} in the middle, {late[late.Count * 9 / 10]:F2} at the top, heard at {h.LevelDb:F1} dB");
            Assert.InRange(normal, 0.14f, 0.34f);
        }
        var sudden = speech.Select(x => x * 0.12f).Concat(speech.Select(x => x * 0.6f)).ToArray(); // 14 dB up
        var s = Talk(sound: sudden);
        var loud = s.Loudness.Skip(s.Loudness.Count * 6 / 10).OrderBy(x => x).ToList();
        print.WriteLine($"screaming: {loud[loud.Count / 2]:F2} in the middle, {loud[loud.Count * 9 / 10]:F2} at the top");
        Assert.True(loud[loud.Count / 2] > Tuning.VoiceNoiseThreshold);
    }

    [Fact]
    public void Background_noise_is_not_sent()
    {
        var dice = new Random(3); float low = 0;
        var noise = Enumerable.Range(0, SpeechRate * 6).Select(_ => (low += ((float)dice.NextDouble() - 0.5f - low) * 0.2f) * 0.012f).ToArray();
        var h = Talk(sound: noise);
        print.WriteLine($"fan noise at {Db(Rms(noise)):F0} dB: {h.Sent} of {h.Frames} frames sent");
        Assert.True(h.Sent < h.Frames * 0.12);
        var mixed = noise.Concat(speech.Select((x, i) => x * 0.2f + noise[i % noise.Length])).ToArray();
        var t = Talk(sound: mixed);
        Assert.True(t.Sent > speech.Length / (double)SpeechRate * 50 * 0.7, $"only {t.Sent} frames of speech got through");
    }

    [Fact]
    public void A_lost_frame_is_replaced_by_its_copy()
    {
        var frames = new List<byte[]>();
        new VoiceInput(SpeechRate, (opus, _) => { if (opus.Length > 0) frames.Add(opus.ToArray()); }).Push(speech);
        VoiceDecoder whole = new VoiceDecoder(), copies = new VoiceDecoder(), guesses = new VoiceDecoder();
        double said = 0, withCopy = 0, guessing = 0;
        float[] a = new float[960], b = new float[960], c = new float[960];
        for (int i = 0; i + 1 < frames.Count; i++)
        {
            whole.Play(frames[i], a);
            if (i % 5 != 4) { copies.Play(frames[i], b); guesses.Play(frames[i], c); continue; }
            copies.Recover(frames[i + 1], b); guesses.Conceal(c);
            for (int k = 0; k < 960; k++) { said += a[k] * a[k]; withCopy += (a[k] - b[k]) * (a[k] - b[k]); guessing += (a[k] - c[k]) * (a[k] - c[k]); }
        }
        print.WriteLine($"{frames.Average(f => f.Length) * 0.4:F1} kbit/s; error of a lost frame: {10 * Math.Log10(withCopy / said):F1} dB from its copy, {10 * Math.Log10(guessing / said):F1} dB when guessed");
        Assert.True(withCopy < guessing * 0.6);
    }

    [Fact]
    public void Garbage_and_huge_leaps_do_no_harm()
    {
        var dice = new Random(9);
        var h = Talk(meddle: data => { if (dice.Next(3) == 0) dice.NextBytes(data); });
        Assert.True(h.Mono.All(float.IsFinite));
        var mixer = new VoiceMixer(Out); mixer.Place(1, Vector3.UnitZ, 0);
        var junk = new byte[320]; var into = new float[1024];
        for (int i = 0; i < 3000; i++)
        {
            dice.NextBytes(junk);
            mixer.Hear(1, (ushort)dice.Next(65536), new ReadOnlySpan<byte>(junk, 0, dice.Next(321)), i * 0.01);
            mixer.Render(into, 2, i * 0.01);
            Assert.True(into.All(x => Math.Abs(x) <= 1));
        }
    }

    [Fact]
    public void Seven_voices_at_once_are_cheap()
    {
        var frames = new List<byte[]>();
        var input = new VoiceInput(SpeechRate, (opus, _) => frames.Add(opus.ToArray()));
        input.Push(speech);
        var mixer = new VoiceMixer(Out); var into = new float[2048];
        for (byte id = 1; id <= 7; id++) mixer.Place(id, new Vector3(id, 0, 3), id == 7 ? VoiceTone.Dying | VoiceTone.MouthUnderwater : 0);
        double Run(int rounds)
        {
            var w = Stopwatch.StartNew(); double worst = 0;
            for (int i = 0, sent = 0; i < rounds; i++)
            {
                double now = i * 1024.0 / Out;
                for (; sent < now / 0.02; sent++) for (byte id = 1; id <= 7; id++) { var f = frames[(sent + id * 31) % frames.Count]; if (f.Length > 0) mixer.Hear(id, (ushort)sent, f, now); }
                double t = w.Elapsed.TotalMilliseconds; mixer.Render(into, 2, now); worst = Math.Max(worst, w.Elapsed.TotalMilliseconds - t);
            }
            print.WriteLine($"{w.Elapsed.TotalMilliseconds / rounds:F2} ms per block of 21 ms, worst {worst:F1}");
            return w.Elapsed.TotalMilliseconds / rounds;
        }
        Run(200);
        Assert.True(Run(400) < 8);
    }
}
