using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// Ground, rafts and water for loose gore, straight from a WorldState. Set Time once per frame; heights are remembered on a
    /// small lattice, because hundreds of drops land within the same few metres.
    /// </summary>
    public sealed class GoreWorld : IGoreWorld
    {
        const int GroundSlots = 4096, WaterSlots = 1024; // powers of two
        const float GroundStep = 0.5f, WaterStep = 1f;
        const long Nothing = long.MinValue;

        struct Deck { public int Id; public RaftState Raft; public Vector3 Centre; public float Reach; }

        public WorldState State { get => state; set { state = value; Time = time; } }
        /// <summary>The moment being drawn. Setting it also takes note of where the rafts are.</summary>
        public double Time { get => time; set { time = value; beat++; NoteRafts(); } }

        WorldState state; double time; int beat = 1;
        readonly List<Deck> decks = new List<Deck>(Tuning.MaxRafts);
        readonly long[] groundKey = new long[GroundSlots], waterKey = new long[WaterSlots]; readonly int[] waterBeat = new int[WaterSlots];
        readonly float[] ground = new float[GroundSlots], water = new float[WaterSlots];

        public GoreWorld(WorldState state) { for (int i = 0; i < GroundSlots; i++) groundKey[i] = Nothing; for (int i = 0; i < WaterSlots; i++) waterKey[i] = Nothing; State = state; }

        void NoteRafts()
        {
            decks.Clear();
            if (state == null) return;
            foreach (var kv in state.Rafts)
            {
                var r = kv.Value; if (r.Cells.Count == 0) continue;
                var sum = Vector3.Zero; foreach (var c in r.Cells) sum += c.Key.LocalCentre;
                var mid = sum / r.Cells.Count; float reach = 0; foreach (var c in r.Cells) reach = MathF.Max(reach, Vector3.DistanceSquared(mid, c.Key.LocalCentre));
                decks.Add(new Deck { Id = kv.Key, Raft = r, Centre = r.ToWorld(mid), Reach = MathF.Sqrt(reach) + Tuning.CellSize });
            }
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        static int Slot(int x, int z, int slots) => (int)(unchecked((uint)(x * 73856093 ^ z * 19349663)) & (uint)(slots - 1));

        float GroundAt(int x, int z)
        {
            long key = Key(x, z); int s = Slot(x, z, GroundSlots);
            if (groundKey[s] != key) { groundKey[s] = key; ground[s] = WorldGen.Height(x * GroundStep, z * GroundStep); }
            return ground[s];
        }

        public float Ground(float x, float z)
        {
            x /= GroundStep; z /= GroundStep; int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z); float fx = x - ix, fz = z - iz;
            float a = GroundAt(ix, iz), b = GroundAt(ix + 1, iz), c = GroundAt(ix, iz + 1), d = GroundAt(ix + 1, iz + 1);
            return (a + (b - a) * fx) * (1 - fz) + (c + (d - c) * fx) * fz;
        }

        public float WaterHeight(float x, float z)
        {
            int ix = (int)MathF.Round(x / WaterStep), iz = (int)MathF.Round(z / WaterStep), s = Slot(ix, iz, WaterSlots); long key = Key(ix, iz);
            if (waterKey[s] != key || waterBeat[s] != beat) { waterKey[s] = key; waterBeat[s] = beat; water[s] = OceanWaves.Height(ix * WaterStep, iz * WaterStep, time, state == null ? 0 : state.Storm01); }
            return water[s];
        }

        public bool Sweep(Vector3 from, Vector3 to, float radius, out Vector3 point, out Vector3 normal, out int raftId)
        {
            for (int i = 0; i < decks.Count; i++)
            {
                var d = decks[i]; float reach = d.Reach + radius; float dx = to.X - d.Centre.X, dz = to.Z - d.Centre.Z;
                if (dx * dx + dz * dz > reach * reach || MathF.Abs(to.Y - d.Centre.Y) > 4) continue;
                var a = d.Raft.ToLocal(from); var b = d.Raft.ToLocal(to);
                if (a.Y < -Tuning.DeckThickness || b.Y > radius) continue;
                float t = a.Y > radius ? (a.Y - radius) / MathF.Max(1e-5f, a.Y - b.Y) : 0; var on = Vector3.Lerp(a, b, t);
                if (!RaftBuilding.OverDeck(d.Raft, on)) continue;
                on.Y = 0; point = d.Raft.ToWorld(on); normal = Vector3.Transform(Vector3.UnitY, d.Raft.Rotation); raftId = d.Id;
                return true;
            }
            raftId = 0; point = to; normal = Vector3.UnitY;
            if (to.Y > 40) return false;
            float g = Ground(to.X, to.Z);
            if (to.Y - radius > g) return false;
            point.Y = g; const float e = 0.25f;
            normal = Vector3.Normalize(new Vector3(Ground(to.X - e, to.Z) - Ground(to.X + e, to.Z), 2 * e, Ground(to.X, to.Z - e) - Ground(to.X, to.Z + e)));
            return true;
        }

        public Matrix4x4 RaftToWorld(int raftId)
        {
            if (raftId == 0 || state == null || !state.Rafts.TryGetValue(raftId, out var r)) return Matrix4x4.Identity;
            var m = Matrix4x4.CreateFromQuaternion(r.Rotation); m.Translation = r.Position; return m;
        }
    }
}
