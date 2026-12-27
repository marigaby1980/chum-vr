using System;
using System.Collections.Generic;
using System.Threading;

namespace Chum.Net
{
    /// <summary>
    /// A VoiceInput that does its work on another core, because encoding a frame takes a headset milliseconds that the picture needs. Everything here is called
    /// from one thread, and that is also the one the finished frames are handed over on: at the next Step after they are ready, so within a frame or two.
    /// </summary>
    public sealed class VoiceInputAside
    {
        readonly VoiceInput input; readonly VoiceInput.FrameHandler emit; readonly WaitCallback work;
        readonly List<(int Size, float Loudness)> made = new List<(int, float)>(); byte[] packets = new byte[VoiceFormat.MaxBytes * 8]; int packed;
        float[] waiting = new float[9600], taken = new float[9600]; int waitingCount, takenCount; volatile bool busy;

        public bool Muted { get; set; }
        public bool PushToTalk { get; set; }
        public bool TalkHeld { get; set; }
        public float Gain { get; set; } = 1;
        public float Overheard { get; set; }
        /// <summary>See VoiceInput; as of the last finished frame.</summary>
        public float Loudness { get; private set; }
        public bool Talking { get; private set; }
        /// <summary>What went wrong over there, once. Null when all is well.</summary>
        public Exception Trouble { get; private set; }

        public VoiceInputAside(int microphoneRate, VoiceInput.FrameHandler emit, int effort = 3)
        {
            this.emit = emit; input = new VoiceInput(microphoneRate, Keep, effort); work = _ => Work();
        }

        public void Push(ReadOnlySpan<float> samples)
        {
            // Two seconds without an answer: the machine is standing still, and old words help nobody.
            if (waitingCount + samples.Length > 96000) waitingCount = 0;
            if (waitingCount + samples.Length > waiting.Length) Array.Resize(ref waiting, Math.Max(waiting.Length * 2, waitingCount + samples.Length));
            samples.CopyTo(new Span<float>(waiting, waitingCount, samples.Length)); waitingCount += samples.Length;
        }

        /// <summary>Call once or twice a frame: hands over what is finished and passes on what has come in.</summary>
        public void Step()
        {
            if (busy) return;
            int at = 0; foreach (var f in made) { emit(new ReadOnlySpan<byte>(packets, at, f.Size), f.Loudness); at += f.Size; }
            made.Clear(); packed = 0; Loudness = input.Loudness; Talking = input.Talking;
            if (waitingCount == 0) return;
            (waiting, taken) = (taken, waiting); takenCount = waitingCount; waitingCount = 0;
            input.Muted = Muted; input.PushToTalk = PushToTalk; input.TalkHeld = TalkHeld; input.Gain = Gain; input.Overheard = Overheard;
            busy = true; ThreadPool.UnsafeQueueUserWorkItem(work, null);
        }

        // ------------------------------------------------------------------ over there

        void Work()
        {
            try { input.Push(new ReadOnlySpan<float>(taken, 0, takenCount)); }
            catch (Exception e) { Trouble ??= e; }
            finally { busy = false; }
        }

        void Keep(ReadOnlySpan<byte> opus, float loudness)
        {
            if (packed + opus.Length > packets.Length) Array.Resize(ref packets, packets.Length * 2);
            opus.CopyTo(new Span<byte>(packets, packed, opus.Length)); packed += opus.Length; made.Add((opus.Length, loudness));
        }
    }
}
