using System;
using System.Text;

namespace Chum.Net
{
    /// <summary>
    /// Reads what NetWriter wrote, straight out of the received bytes. Data comes from strangers: reading past the end never
    /// throws, it returns zeros and sets Failed, and whoever is decoding checks that once before believing any of it.
    /// </summary>
    public ref struct NetReader
    {
        readonly ReadOnlySpan<byte> data;
        int bits;

        public NetReader(ReadOnlySpan<byte> data) { this.data = data; bits = 0; Failed = false; }

        /// <summary>True once anything was missing or nonsensical. Stays true.</summary>
        public bool Failed { get; private set; }
        public int BitsLeft => Failed ? 0 : data.Length * 8 - bits;

        /// <summary>Marks the data as bad; everything read from here on is zero.</summary>
        public void Fail() => Failed = true;

        public uint Bits(int count)
        {
            if (count <= 0) return 0;
            if (Failed || bits + count > data.Length * 8) { Failed = true; return 0; }
            int at = bits >> 3, shift = bits & 7, have = 8 - shift;
            ulong value = (ulong)data[at] >> shift;
            while (have < count) { value |= (ulong)data[++at] << have; have += 8; }
            bits += count;
            return count == 32 ? (uint)value : (uint)value & ((1u << count) - 1);
        }

        public bool Bool() => Bits(1) != 0;
        public byte Byte() => (byte)Bits(8);
        public ushort UShort() => (ushort)Bits(16);
        public uint UInt() => Bits(32);
        public ulong ULong() { ulong low = Bits(32); return low | (ulong)Bits(32) << 32; }

        /// <summary>Any finite number; NaN and infinities count as damage.</summary>
        public float Float()
        {
            float v = BitConverter.Int32BitsToSingle(unchecked((int)Bits(32)));
            if (float.IsNaN(v) || float.IsInfinity(v)) { Failed = true; return 0; }
            return v;
        }

        public double Double()
        {
            double v = BitConverter.Int64BitsToDouble(unchecked((long)ULong()));
            if (double.IsNaN(v) || double.IsInfinity(v)) { Failed = true; return 0; }
            return v;
        }

        public uint VarUInt()
        {
            uint value = 0;
            for (int shift = 0; shift < 32; shift += 4)
            {
                uint group = Bits(5);
                value |= (group & 15) << shift;
                if ((group & 16) == 0) return value;
            }
            Failed = true;
            return 0;
        }

        /// <summary>A count or index that has to stay below limit.</summary>
        public int Count(int limit)
        {
            uint n = VarUInt();
            if (n > (uint)limit) { Failed = true; return 0; }
            return (int)n;
        }

        public int VarInt() { uint v = VarUInt(); return unchecked((int)(v >> 1) ^ -(int)(v & 1)); }

        public string Text(int maxChars)
        {
            int count = Count(maxChars * 4);
            if (count == 0 || count * 8 > BitsLeft) { if (count > 0) Failed = true; return ""; }
            Span<byte> utf8 = count <= 256 ? stackalloc byte[count] : new byte[count];
            for (int i = 0; i < count; i++) utf8[i] = (byte)Bits(8);
            string s = Encoding.UTF8.GetString(utf8); // bad sequences become replacement characters
            return s.Length > maxChars ? s.Substring(0, maxChars) : s;
        }

        public void Align() { if ((bits & 7) != 0) Bits(8 - (bits & 7)); }

        public ReadOnlySpan<byte> Bytes(int count)
        {
            Align();
            if (Failed || count < 0 || (bits >> 3) + count > data.Length) { Failed = true; return default; }
            var slice = data.Slice(bits >> 3, count);
            bits += count * 8;
            return slice;
        }

        /// <summary>Everything not read yet, from the next whole byte.</summary>
        public ReadOnlySpan<byte> Rest() => Bytes(Math.Max(0, data.Length - ((bits + 7) >> 3)));
    }
}
