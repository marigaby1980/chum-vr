// Not part of Concentus: added for this game. See CHANGES.txt.
using System;
using System.Collections.Generic;

namespace Concentus.Common
{
    /// <summary>
    /// Arrays that live no longer than one Encode or Decode. The codec asks for hundreds of them in every 20 ms of speech; thrown away each time, they would
    /// keep the garbage collector busy in the middle of a game. Between Begin and End they come from here and go back all at once. Without a Begin on this
    /// thread each is an ordinary new array. Like new ones, they are handed out empty.
    /// </summary>
    public sealed class Scratch
    {
        [ThreadStatic] static Scratch current;

        /// <summary>For tests: whatever is handed back is filled with rubbish, so that anybody who still holds on to it gives himself away.</summary>
        public bool Spoil;

        readonly Pile<int> ints = new Pile<int>(); readonly Pile<short> shorts = new Pile<short>(); readonly Pile<sbyte> sbytes = new Pile<sbyte>(); readonly Pile<byte> bytes = new Pile<byte>();
        readonly Pile<float> floats = new Pile<float>(); readonly Pile<uint> uints = new Pile<uint>(); readonly Pile<int[]> intRows = new Pile<int[]>(); readonly Pile<short[]> shortRows = new Pile<short[]>(); readonly Pile<sbyte[]> sbyteRows = new Pile<sbyte[]>();

        public void Begin() { if (current != null) throw new InvalidOperationException("One call of the codec inside another."); current = this; }

        public void End()
        {
            current = null;
            if (Spoil) { ints.Rot(-1431655766); shorts.Rot(-21846); sbytes.Rot(-86); bytes.Rot(170); floats.Rot(-3e7f); uints.Rot(2863311530); }
            ints.Back(); shorts.Back(); sbytes.Back(); bytes.Back(); floats.Back(); uints.Back(); intRows.Back(); shortRows.Back(); sbyteRows.Back();
        }

        internal static int[] Ints(int n) { var c = current; return c == null ? new int[n] : c.ints.Take(n); }
        internal static short[] Shorts(int n) { var c = current; return c == null ? new short[n] : c.shorts.Take(n); }
        internal static sbyte[] SBytes(int n) { var c = current; return c == null ? new sbyte[n] : c.sbytes.Take(n); }
        internal static byte[] Bytes(int n) { var c = current; return c == null ? new byte[n] : c.bytes.Take(n); }
        internal static float[] Floats(int n) { var c = current; return c == null ? new float[n] : c.floats.Take(n); }
        internal static uint[] UInts(int n) { var c = current; return c == null ? new uint[n] : c.uints.Take(n); }

        internal static int[][] Ints(int x, int y) { var c = current; var a = c == null ? new int[x][] : c.intRows.Take(x); for (int i = 0; i < x; i++) a[i] = Ints(y); return a; }
        internal static short[][] Shorts(int x, int y) { var c = current; var a = c == null ? new short[x][] : c.shortRows.Take(x); for (int i = 0; i < x; i++) a[i] = Shorts(y); return a; }
        internal static sbyte[][] SBytes(int x, int y) { var c = current; var a = c == null ? new sbyte[x][] : c.sbyteRows.Take(x); for (int i = 0; i < x; i++) a[i] = SBytes(y); return a; }

        /// <summary>Arrays of one type, sorted by length. All that were taken go back together.</summary>
        sealed class Pile<T>
        {
            sealed class Shelf { public T[][] Arrays = new T[4][]; public int Out, Have; }
            readonly Dictionary<int, Shelf> shelves = new Dictionary<int, Shelf>(); readonly List<Shelf> open = new List<Shelf>();

            public T[] Take(int n)
            {
                if (!shelves.TryGetValue(n, out var s)) shelves[n] = s = new Shelf();
                if (s.Out == 0) open.Add(s);
                if (s.Out < s.Have) { var old = s.Arrays[s.Out++]; Array.Clear(old, 0, n); return old; }
                if (s.Have == s.Arrays.Length) Array.Resize(ref s.Arrays, s.Have * 2);
                s.Out++; return s.Arrays[s.Have++] = new T[n];
            }

            public void Rot(T rubbish) { foreach (var s in open) for (int i = 0; i < s.Out; i++) Array.Fill(s.Arrays[i], rubbish); }
            public void Back() { for (int i = 0; i < open.Count; i++) open[i].Out = 0; open.Clear(); }
        }
    }
}
