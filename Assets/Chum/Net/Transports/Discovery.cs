using System;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>"Is anybody playing here?" and the reply, as small packets outside any connection.</summary>
    static class Discovery
    {
        const uint Asking = 0x3F4D5643, Answering = 0x214D5643; // "CVM?" and "CVM!" on the wire

        public static void Question(NetWriter w) { w.Clear(); w.UInt(Asking); w.UShort(Tuning.ProtocolVersion); }

        public static bool IsQuestion(ReadOnlySpan<byte> data)
        {
            var r = new NetReader(data);
            return r.UInt() == Asking && !r.Failed;
        }

        public static void Answer(NetWriter w, string name, int players, int maxPlayers)
        {
            w.Clear(); w.UInt(Answering); w.UShort(Tuning.ProtocolVersion);
            w.Byte((byte)players); w.Byte((byte)maxPlayers); w.Text(name, 32);
        }

        public static bool Read(ReadOnlySpan<byte> data, out string name, out int players, out int maxPlayers, out int version)
        {
            var r = new NetReader(data);
            bool ours = r.UInt() == Answering;
            version = r.UShort(); players = r.Byte(); maxPlayers = r.Byte(); name = Protocol.CleanSentence(r.Text(32));
            return ours && !r.Failed;
        }
    }
}
