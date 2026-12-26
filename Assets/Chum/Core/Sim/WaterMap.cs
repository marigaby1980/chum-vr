using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// Depth of the water on a coarse lattice, filled in square by square where something swims. Animals feel ahead of
    /// themselves many times a tick, which is too often to work out the real terrain. One per simulation, never shared.
    /// </summary>
    public sealed class WaterMap
    {
        public const float Cell = 1.5f;
        const int Bits = 5, TileSide = 1 << Bits, Tiles = 44, Side = Tiles * TileSide, Half = Side / 2;
        readonly float[][] tiles = new float[Tiles * Tiles][];

        float At(int x, int z)
        {
            int i = (z >> Bits) * Tiles + (x >> Bits);
            var t = tiles[i] ?? Fill(i, x >> Bits, z >> Bits);
            return t[((z & (TileSide - 1)) << Bits) + (x & (TileSide - 1))];
        }

        float[] Fill(int i, int tx, int tz)
        {
            var t = new float[TileSide * TileSide];
            for (int z = 0; z < TileSide; z++)
                for (int x = 0; x < TileSide; x++)
                    t[(z << Bits) + x] = WorldGen.Depth(((tx << Bits) + x - Half) * Cell, ((tz << Bits) + z - Half) * Cell);
            return tiles[i] = t;
        }

        /// <summary>Metres of still water, good to a few decimetres. Exact depths come from WorldGen.Depth.</summary>
        public float Depth(float x, float z)
        {
            float fx = x / Cell + Half, fz = z / Cell + Half;
            if (!(fx >= 1 && fz >= 1 && fx < Side - 2 && fz < Side - 2)) return 60;
            int ix = (int)fx, iz = (int)fz; fx -= ix; fz -= iz;
            float a = At(ix, iz), b = At(ix + 1, iz), c = At(ix, iz + 1), d = At(ix + 1, iz + 1);
            a += (b - a) * fx; c += (d - c) * fx;
            return a + (c - a) * fz;
        }

        /// <summary>Is there at least this much water all the way along a straight line?</summary>
        public bool Clear(Vector3 from, Vector3 to, float need)
        {
            float dx = to.X - from.X, dz = to.Z - from.Z, l = MathF.Sqrt(dx * dx + dz * dz);
            int n = Math.Min(80, (int)(l / 1.2f) + 1);
            for (int i = 1; i <= n; i++) { float t = (float)i / n; if (Depth(from.X + dx * t, from.Z + dz * t) < need) return false; }
            return true;
        }
    }

    /// <summary>
    /// The ways through swimmable water to one swimmer, for when a reef or a sandbar is in between: a square of 72 m around
    /// them holding the length of the shortest way from every spot.
    /// </summary>
    public sealed class WaterPaths
    {
        public const int N = 49, Cells = N * N;
        const int Mid = N / 2; const ushort Far = ushort.MaxValue;
        readonly ushort[] cost = new ushort[Cells];
        readonly short[] queue = new short[Cells + 1];
        readonly bool[] queued = new bool[Cells];
        Vector3 centre;

        public double BuiltAt = -1000;
        public Vector3 Centre => centre;

        public Vector3 PointAt(int i) => new Vector3(centre.X + (i % N - Mid) * WaterMap.Cell, 0, centre.Z + (i / N - Mid) * WaterMap.Cell);
        int IndexOf(Vector3 p)
        {
            int x = (int)MathF.Floor((p.X - centre.X) / WaterMap.Cell + 0.5f) + Mid, z = (int)MathF.Floor((p.Z - centre.Z) / WaterMap.Cell + 0.5f) + Mid;
            return (uint)x < N && (uint)z < N ? z * N + x : -1;
        }
        /// <summary>Metres to swim from a cell; infinity where there is no way.</summary>
        public float LengthAt(int i) => cost[i] == Far ? float.PositiveInfinity : cost[i] * (WaterMap.Cell / 2);
        public float Length(Vector3 from) { int i = IndexOf(from); return i < 0 ? float.PositiveInfinity : LengthAt(i); }

        public void Build(WaterMap map, Vector3 target, float need, double now)
        {
            centre = target; BuiltAt = now;
            Array.Fill(cost, Far); Array.Clear(queued, 0, Cells);
            int start = Mid * N + Mid, head = 0, tail = 0;
            cost[start] = 0; queue[tail++] = (short)start; queued[start] = true;
            while (head != tail)
            {
                int c = queue[head]; head = head == Cells ? 0 : head + 1; queued[c] = false;
                int cx = c % N, cz = c / N;
                for (int k = 0; k < 8; k++)
                {
                    int dx = k == 0 || k == 4 || k == 5 ? 1 : k == 1 || k == 6 || k == 7 ? -1 : 0, dz = k == 2 || k == 4 || k == 6 ? 1 : k == 3 || k == 5 || k == 7 ? -1 : 0;
                    int x = cx + dx, z = cz + dz;
                    if ((uint)x >= N || (uint)z >= N) continue;
                    int n = z * N + x, price = cost[c] + (k < 4 ? 2 : 3);
                    if (price >= cost[n]) continue;
                    float wx = centre.X + (x - Mid) * WaterMap.Cell, wz = centre.Z + (z - Mid) * WaterMap.Cell;
                    if (map.Depth(wx, wz) < need) continue;
                    if (k >= 4 && (map.Depth(wx - dx * WaterMap.Cell, wz) < need || map.Depth(wx, wz - dz * WaterMap.Cell) < need)) continue;
                    cost[n] = (ushort)price;
                    if (queued[n]) continue;
                    queued[n] = true; queue[tail] = (short)n; tail = tail == Cells ? 0 : tail + 1;
                }
            }
        }

        /// <summary>Where to head from here: the furthest point along the way that can be swum to in a straight line. False when off the map or cut off.</summary>
        public bool Next(WaterMap map, Vector3 from, float need, out Vector3 next)
        {
            next = centre;
            int i = IndexOf(from);
            if (i < 0) return false;
            if (cost[i] == Far)
            {
                // Standing on a lattice point that reads too shallow: step to the best one next to it.
                int cx = i % N, cz = i / N, near = -1;
                for (int z = Math.Max(0, cz - 1); z <= Math.Min(N - 1, cz + 1); z++)
                    for (int x = Math.Max(0, cx - 1); x <= Math.Min(N - 1, cx + 1); x++)
                        if (cost[z * N + x] != Far && (near < 0 || cost[z * N + x] < cost[near])) near = z * N + x;
                if (near < 0) return false;
                next = PointAt(near); return true;
            }
            bool any = false;
            for (int step = 0; step < 12 && cost[i] > 0; step++)
            {
                int cx = i % N, cz = i / N, best = i;
                for (int z = Math.Max(0, cz - 1); z <= Math.Min(N - 1, cz + 1); z++)
                    for (int x = Math.Max(0, cx - 1); x <= Math.Min(N - 1, cx + 1); x++)
                        if (cost[z * N + x] < cost[best]) best = z * N + x;
                if (best == i) break;
                i = best;
                var p = PointAt(i);
                if (any && !map.Clear(from, p, need)) break;
                next = p; any = true;
            }
            return true;
        }
    }
}
