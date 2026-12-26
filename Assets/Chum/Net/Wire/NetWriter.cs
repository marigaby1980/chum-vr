using System;
using System.Text;

namespace Chum.Net
{
    /// <summary>
    /// Packs values bit by bit into a byte buffer that is reused, so writing a packet allocates nothing once the buffer has
    /// grown to size. Remember Position and Rewind to it to take back something that turned out not to fit.
    /// </summary>
    public sealed class NetWriter
    {
        byte[] buffer;
        int bits;

        public NetWriter(int capacity = 1200) { buffer = new byte[Math.Max(16, capacity)]; }

        /// <summary>Bits written so far.</summary>
        public int Position => bits;
        public int ByteCount => (bits + 7) >> 3;
        public bool IsEmpty => bits == 0;

        public ReadOnlySpan<byte> Data
        {
            get
            {
                int used = bits & 7;
                if (used != 0) buffer[bits >> 3] &= (byte)((1 << used) - 1); // a rewind may have left old bits behind
                return new ReadOnlySpan<byte>(buffer, 0, ByteCount);
            }
        }

        public void Clear() => bits = 0;
        public void Rewind(int position) => bits = position;

        void Reserve(int more)
        {
            int need = ((bits + more + 7) >> 3) + 8; // Bits may touch a few bytes past the end
            if (need > buffer.Length) Array.Resize(ref buffer, Math.Max(need, buffer.Length * 2));
        }

        /// <summary>Writes the low count (0..32) bits of value.</summary>
        public void Bits(uint value, int count)
        {
            if (count <= 0) return;
            Reserve(count);
            int at = bits >> 3, shift = bits & 7;
            ulong window = (count == 32 ? value : value & ((1u << count) - 1)) & 0xFFFFFFFFul;
            window <<= shift;
            buffer[at] = (byte)((buffer[at] & ((1 << shift) - 1)) | (byte)window);
            for (int left = shift + count - 8; left > 0; left -= 8) { window >>= 8; buffer[++at] = (byte)window; }
            bits += count;
        }

        public void Bool(bool value) => Bits(value ? 1u : 0u, 1);
        public void Byte(byte value) => Bits(value, 8);
        public void UShort(ushort value) => Bits(value, 16);
        public void UInt(uint value) => Bits(value, 32);
        public void ULong(ulong value) { Bits((uint)value, 32); Bits((uint)(value >> 32), 32); }
        public void Float(float value) => Bits(unchecked((uint)BitConverter.SingleToInt32Bits(value)), 32);
        public void Double(double value) => ULong(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)));

        /// <summary>Small numbers take 5 bits, large ones up to 40.</summary>
        public void VarUInt(uint value)
        {
            while (value > 15) { Bits((value & 15) | 16, 5); value >>= 4; }
            Bits(value, 5);
        }

        public void VarInt(int value) => VarUInt(unchecked((uint)((value << 1) ^ (value >> 31))));

        public void Text(string value, int maxChars)
        {
            value ??= "";
            if (value.Length > maxChars) value = value.Substring(0, char.IsHighSurrogate(value[maxChars - 1]) ? maxChars - 1 : maxChars);
            int count = Encoding.UTF8.GetByteCount(value);
            VarUInt((uint)count);
            Span<byte> utf8 = count <= 256 ? stackalloc byte[count] : new byte[count];
            Encoding.UTF8.GetBytes(value, utf8);
            foreach (byte b in utf8) Bits(b, 8);
        }

        /// <summary>Pads with zeros to the next whole byte.</summary>
        public void Align() { if ((bits & 7) != 0) Bits(0, 8 - (bits & 7)); }

        /// <summary>Raw bytes, starting on a byte boundary.</summary>
        public void Bytes(ReadOnlySpan<byte> data)
        {
            Align();
            Reserve(data.Length * 8);
            data.CopyTo(new Span<byte>(buffer, bits >> 3, data.Length));
            bits += data.Length * 8;
        }

        /// <summary>Appends bits that were packed earlier, wherever the write position happens to be.</summary>
        public void CopyBits(ReadOnlySpan<byte> from, int count)
        {
            Reserve(count);
            int i = 0;
            for (; count >= 32; count -= 32, i += 4)
                Bits((uint)(from[i] | from[i + 1] << 8 | from[i + 2] << 16 | from[i + 3] << 24), 32);
            for (; count > 0; count -= 8, i++) Bits(from[i], Math.Min(8, count));
        }
    }
}
