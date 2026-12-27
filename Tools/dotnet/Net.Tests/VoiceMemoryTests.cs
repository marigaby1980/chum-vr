using System;
using System.Collections.Generic;
using System.Threading;
using Chum.Net;
using Concentus;
using Concentus.Common;
using Concentus.Enums;
using Xunit;

/// <summary>The codec works in memory that it uses again and again, and on another core. Neither may be heard.</summary>
public class VoiceMemoryTests
{
    /// <summary>Speech-like, hiss, a chord, silence and a scream that clips, with hard cuts between them.</summary>
    static float[] Sound(int f, ref double phase, Random rnd)
    {
        int kind = f / 40 % 5; var mic = new float[VoiceFormat.MicFrame]; double pitch = kind == 4 ? 420 : 130 + 40 * Math.Sin(f * 0.07), loud = kind == 4 ? 2 : kind == 3 ? 0 : 0.12 * Math.Max(0, Math.Sin(f * 0.21)) + 0.01;
        for (int i = 0; i < mic.Length; i++)
        {
            phase += pitch / VoiceFormat.MicRate; double s = 0;
            if (kind == 1) s = rnd.NextDouble() - 0.5; else if (kind == 2) s = Math.Sin(phase * 2 * Math.PI) + Math.Sin(phase * 2.52 * Math.PI) + Math.Sin(phase * 3 * Math.PI);
            else for (int h = 1; h < 24; h++) { double hz = h * pitch; s += Math.Sin(phase * h * 2 * Math.PI) * (Math.Exp(-Math.Pow((hz - 600) / 200, 2)) + 0.6 * Math.Exp(-Math.Pow((hz - 1300) / 300, 2)) + 0.1 / h); }
            mic[i] = (float)Math.Clamp(loud * (s + (rnd.NextDouble() - 0.5) * 0.2), -1, 1);
        }
        return mic;
    }

    static (IOpusEncoder, IOpusDecoder) Codec(int effort)
    {
        OpusCodecFactory.AttemptToUseNativeLibrary = false; var e = OpusCodecFactory.CreateEncoder(VoiceFormat.MicRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        e.Bitrate = VoiceFormat.Bitrate; e.UseVBR = true; e.SignalType = OpusSignal.OPUS_SIGNAL_VOICE; e.Complexity = effort; e.UseInbandFEC = true; e.PacketLossPercent = 20; return (e, OpusCodecFactory.CreateDecoder(VoiceFormat.SpeakerRate, 1));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void Memory_used_again_gives_the_same_sound_bit_for_bit(int effort)
    {
        // The second pair gets back arrays full of rubbish in every frame. Anything it wrongly kept from one frame to the next would show.
        var (e0, d0) = Codec(effort); var (e1, d1) = Codec(effort); var forE = new Scratch { Spoil = true }; var forD = new Scratch { Spoil = true };
        double phase = 0; var rnd = new Random(5); byte[] b0 = new byte[400], b1 = new byte[400]; float[] s0 = new float[VoiceFormat.SpeakerFrame], s1 = new float[VoiceFormat.SpeakerFrame];
        for (int f = 0; f < 500; f++)
        {
            var mic = Sound(f, ref phase, rnd); int n0 = e0.Encode(mic, mic.Length, b0, b0.Length); forE.Begin(); int n1 = e1.Encode(mic, mic.Length, b1, b1.Length); forE.End();
            Assert.True(b0.AsSpan(0, n0).SequenceEqual(b1.AsSpan(0, n1)), "encoded frame " + f);
            void Both(int n, bool earlier) { d0.Decode(b0.AsSpan(0, n), s0, s0.Length, earlier); forD.Begin(); d1.Decode(b1.AsSpan(0, n), s1, s1.Length, earlier); forD.End(); Assert.True(s0.AsSpan().SequenceEqual(s1), "decoded frame " + f); }
            int lost = f % 23; if (lost == 5 || lost == 11 || lost == 12) Both(0, false); else { if (lost == 6) Both(n0, true); Both(n0, false); }
        }
    }

    [Fact]
    public void Talking_leaves_little_to_clear_away()
    {
        var e = new VoiceEncoder(3); var d = new VoiceDecoder(); double phase = 0; var rnd = new Random(2); var bytes = new byte[VoiceFormat.MaxBytes]; var ear = new float[VoiceFormat.SpeakerFrame]; long forE = 0, forD = 0; int n = 0;
        for (int f = 0; f < 450; f++)
        {
            var mic = Sound(f, ref phase, rnd); long a = GC.GetAllocatedBytesForCurrentThread(); int size = e.Encode(mic, bytes); long b = GC.GetAllocatedBytesForCurrentThread(); d.Play(bytes.AsSpan(0, size), ear); long c = GC.GetAllocatedBytesForCurrentThread();
            if (f >= 250) { forE += b - a; forD += c - b; n++; }
        }
        Assert.True(forE / n < 12000 && forD / n < 3000, $"{forE / n} bytes to encode a frame, {forD / n} to decode one");
    }

    [Fact]
    public void On_another_core_it_says_the_same_in_the_same_order()
    {
        var here = new List<string>(); var there = new List<string>(); var main = Thread.CurrentThread; bool strayed = false;
        var plain = new VoiceInput(48000, (o, l) => here.Add(Convert.ToHexString(o) + l)); var aside = new VoiceInputAside(48000, (o, l) => { strayed |= Thread.CurrentThread != main; there.Add(Convert.ToHexString(o) + l); });
        double phase = 0; var rnd = new Random(3); var chunk = new float[480];
        for (int f = 0; f < 260; f++)
        {
            var mic = Sound(f, ref phase, rnd); // half the rate: every sample twice
            for (int half = 0; half < 2; half++) { for (int i = 0; i < 480; i++) chunk[i] = mic[half * 240 + i / 2]; plain.Push(chunk); aside.Push(chunk); }
            aside.Step(); if (f % 3 == 0) Thread.Sleep(1);
        }
        for (int i = 0; i < 20000 && there.Count < here.Count; i++) { aside.Step(); Thread.Sleep(1); }
        Assert.InRange(here.Count, 258, 260); Assert.Equal(here, there); Assert.False(strayed); Assert.Null(aside.Trouble);
    }
}
