using System;
using Concentus;
using Concentus.Common;
using Concentus.Enums;

namespace Chum.Net
{
    /// <summary>The numbers every part of the voice chain agrees on: 20 ms frames of Opus, 24 kHz going in, 48 kHz coming out.</summary>
    public static class VoiceFormat
    {
        public const int MicRate = 24000, SpeakerRate = 48000;
        public const int MicFrame = MicRate / 50, SpeakerFrame = SpeakerRate / 50;
        public const double FrameSeconds = 0.02;
        public const int Bitrate = 24000;
        public const int MaxBytes = Protocol.MaxVoiceBytes;

        /// <summary>
        /// Level to 0..1 as used for jaws, meters and monsters that listen: 0.25 is normal talking (however sensitive the
        /// microphone, because VoiceInput learns that), 0.35 a raised voice, 1 a scream.
        /// </summary>
        public static float Loudness(float rms) => Math.Min(1f, 0.25f * MathF.Pow(Math.Max(0, rms) / NormalRms, 0.67f));

        /// <summary>What normal talking is brought to before it is encoded: -22 dB below full scale.</summary>
        public const float NormalRms = 0.0794f;
    }

    /// <summary>One microphone's Opus encoder.</summary>
    public sealed class VoiceEncoder
    {
        readonly IOpusEncoder opus; readonly Scratch scratch = new Scratch();

        /// <param name="effort">0..10, processor time against quality. 3 suits a headset, 6 a computer.</param>
        public VoiceEncoder(int effort = 3)
        {
            // The managed codec behaves the same on every device; looking for a native one would only probe for files that are not there.
            OpusCodecFactory.AttemptToUseNativeLibrary = false;
            opus = OpusCodecFactory.CreateEncoder(VoiceFormat.MicRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            opus.Bitrate = VoiceFormat.Bitrate; opus.UseVBR = true; opus.SignalType = OpusSignal.OPUS_SIGNAL_VOICE; opus.Complexity = effort;
            // Every frame carries a rough copy of the one before. Below about 15 % assumed loss the codec saves those bits at this rate.
            opus.UseInbandFEC = true; opus.PacketLossPercent = 20;
        }

        /// <summary>Exactly VoiceFormat.MicFrame samples in; returns the number of bytes written.</summary>
        public int Encode(ReadOnlySpan<float> frame, Span<byte> into)
        {
            scratch.Begin();
            try { return opus.Encode(frame, VoiceFormat.MicFrame, into, into.Length); }
            finally { scratch.End(); }
        }
    }

    /// <summary>One speaker's Opus decoder. Always fills a whole frame, whatever the network delivered or a stranger made up.</summary>
    public sealed class VoiceDecoder
    {
        readonly IOpusDecoder opus; readonly Scratch scratch = new Scratch();

        public VoiceDecoder()
        {
            OpusCodecFactory.AttemptToUseNativeLibrary = false;
            opus = OpusCodecFactory.CreateDecoder(VoiceFormat.SpeakerRate, 1);
        }

        public void Play(ReadOnlySpan<byte> frame, Span<float> into) => Run(frame, into, false);
        /// <summary>The lost frame before this one, from the rough copy inside it.</summary>
        public void Recover(ReadOnlySpan<byte> following, Span<float> into) => Run(following, into, true);
        /// <summary>A guess at what a lost frame sounded like.</summary>
        public void Conceal(Span<float> into) => Run(default, into, false);

        void Run(ReadOnlySpan<byte> data, Span<float> into, bool earlier)
        {
            into = into.Slice(0, VoiceFormat.SpeakerFrame);
            int got = 0;
            scratch.Begin();
            try { got = opus.Decode(data, into, into.Length, earlier); }
            catch (Exception) { /* damaged or made up: silence is the only safe reading */ }
            finally { scratch.End(); }
            if (got < into.Length) into.Slice(Math.Max(0, got)).Clear();
        }
    }
}
