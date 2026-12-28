using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace ShotDump
{
    /// <summary>Turns a WorldState into draw calls with the same code and tables the Unity client uses.</summary>
    public sealed partial class Stage
    {
        public readonly SceneFile Out;
        public readonly bool Desktop;
        public readonly float Aspect;
        public readonly Dictionary<string, float> Tweak;
        public readonly WorldState World = new WorldState();
        public readonly WorldLook Look;
        public double Now = 100;
        public Vector3 Eye; public Quaternion Gaze = Quaternion.Identity; public float Fov = 62;
        public BloodCloud[] Clouds = new BloodCloud[WorldLook.MaxClouds]; public int CloudCount;
        public Vector2 CloudSeed = new Vector2(3, 7);

        readonly Dictionary<string, GlbModel> models = new Dictionary<string, GlbModel>();
        readonly Dictionary<(string, int), int> meshIds = new Dictionary<(string, int), int>();

        public Stage(string project, bool desktop, float aspect, Dictionary<string, float> tweak)
        {
            Out = new SceneFile(project); Desktop = desktop; Aspect = aspect; Tweak = tweak; Look = new WorldLook(desktop); Fx = new FxSim(desktop);
        }

        public float Get(string name, float otherwise) => Tweak.TryGetValue(name, out var v) ? v : otherwise;

        // ------------------------------------------------------------------ camera
        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            var f = Vector3.Normalize(forward); var r = Vector3.Normalize(Vector3.Cross(up, f)); var u = Vector3.Cross(f, r);
            return Quaternion.CreateFromRotationMatrix(new Matrix4x4(r.X, r.Y, r.Z, 0, u.X, u.Y, u.Z, 0, f.X, f.Y, f.Z, 0, 0, 0, 0, 1));
        }

        public void Camera(Vector3 from, Vector3 at, float fov, float roll = 0)
        {
            Eye = from + new Vector3(Get("dx", 0), Get("dy", 0), Get("dz", 0)); Fov = Get("fov", fov);
            Gaze = LookRotation(at - from, Vector3.UnitY) * Quaternion.CreateFromYawPitchRoll(Get("yaw", 0) * MathF.PI / 180, Get("pitch", 0) * MathF.PI / 180, (roll + Get("roll", 0)) * MathF.PI / 180);
        }

        // ------------------------------------------------------------------ models
        public GlbModel Model(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (models.TryGetValue(name, out var m)) return m;
            string f = Path.Combine(Out.Resources, "Models", name + ".glb");
            try { if (File.Exists(f)) m = GlbReader.Read(File.ReadAllBytes(f), name); else Out.Missing.Add(name); }
            catch (Exception e) { Out.Missing.Add(name + " (" + e.Message.Split('\n')[0] + ")"); }
            return models[name] = m;
        }

        int MeshId(GlbModel m, int mesh, bool bind)
        {
            if (!meshIds.TryGetValue((m.Name, mesh), out int id)) meshIds[(m.Name, mesh)] = id = Out.Mesh(m.Meshes[mesh], bind: bind);
            return id;
        }

        static bool IsCreature(MaterialSpec s) => s.Shader == "Chum/Creature" || s.Shader == "Chum/Gore";

        /// <summary>A rigid model at one or many places. move changes a named node's own transform, e.g. to swing a rudder.</summary>
        public void Rigid(string name, IReadOnlyList<Matrix4x4> at, int lod = 0, Func<GlbNode, Matrix4x4?> move = null, Dictionary<string, object> extra = null, Func<string, MaterialSpec> material = null)
        {
            var m = Model(name); if (m == null || at.Count == 0) return;
            lod = Math.Min(lod, m.LodCount - 1);
            var to = new Matrix4x4[m.Nodes.Length];
            for (int i = 0; i < m.Nodes.Length; i++)
            {
                var n = m.Nodes[i];
                var local = Matrix4x4.CreateScale(n.Scale) * Matrix4x4.CreateFromQuaternion(n.Rotation) * Matrix4x4.CreateTranslation(n.Position);
                var turn = move?.Invoke(n); if (turn != null) local = turn.Value * local;
                to[i] = n.Parent >= 0 ? local * to[n.Parent] : local;
                if (n.Mesh < 0 || n.IsCollider || n.Lod != lod) continue;
                var world = new Matrix4x4[at.Count]; for (int k = 0; k < world.Length; k++) world[k] = to[i] * at[k];
                foreach (var part in m.Meshes[n.Mesh].Parts)
                {
                    var spec = material?.Invoke(part.Material) ?? Materials.Find(part.Material);
                    if (n.Name == "sail" && spec.Name == "Leaf") spec = Materials.Find("Sail");
                    Out.Draw(spec, MeshId(m, n.Mesh, IsCreature(spec)), world, part.FirstIndex, part.IndexCount, extra);
                }
            }
        }

        public void Rigid(string name, Matrix4x4 at, int lod = 0, Func<GlbNode, Matrix4x4?> move = null, Dictionary<string, object> extra = null, Func<string, MaterialSpec> material = null) => Rigid(name, new[] { at }, lod, move, extra, material);

        /// <summary>A posed creature. skip leaves out nodes by name.</summary>
        public void Skinned(GlbModel m, Matrix4x4[] palette, Matrix4x4 root, int lod, Dictionary<string, object> extra, Func<GlbNode, bool> skip = null)
        {
            lod = Math.Min(lod, m.LodCount - 1);
            foreach (var n in m.Nodes)
            {
                if (n.Mesh < 0 || n.IsCollider || n.Lod != lod || skip != null && skip(n)) continue;
                var g = m.Meshes[n.Mesh]; int c = g.VertexCount;
                Vector3[] p = new Vector3[c], nn = new Vector3[c]; var t = new Vector4[g.Tangents.Length];
                bool skinned = n.Skin >= 0 && g.Joints.Length == 4 * c;
                for (int i = 0; i < c; i++)
                {
                    Matrix4x4 k = n.ToModel;
                    if (skinned) { var w = g.Weights[i]; k = palette[g.Joints[4 * i]] * w.X + palette[g.Joints[4 * i + 1]] * w.Y + palette[g.Joints[4 * i + 2]] * w.Z + palette[g.Joints[4 * i + 3]] * w.W; }
                    p[i] = Vector3.Transform(g.Positions[i], k);
                    nn[i] = Safe(Vector3.TransformNormal(g.Normals[i], k));
                    if (t.Length > 0) t[i] = new Vector4(Safe(Vector3.TransformNormal(new Vector3(g.Tangents[i].X, g.Tangents[i].Y, g.Tangents[i].Z), k)), g.Tangents[i].W);
                }
                int id = Out.Mesh(g, p, nn, t.Length > 0 ? t : null, true);
                foreach (var part in g.Parts) Out.Draw(Materials.Find(part.Material), id, new[] { root }, part.FirstIndex, part.IndexCount, extra);
            }
        }

        static Vector3 Safe(Vector3 v) { float l = v.Length(); return l > 1e-8f ? v / l : Vector3.UnitY; }

        // ------------------------------------------------------------------ the world every shot has
        void Island()
        {
            var map = WorldMap.Shared;
            Out.Raw<Vector2>("_ChumHeightMap", map.Height, WorldMap.Size, WorldMap.Size, 1, 2, "f4", false);
            var terrain = Materials.Find("Terrain");
            var one = new[] { Matrix4x4.Identity };
            void Ground(MeshData mesh, Vector3 c) => Out.Draw(terrain, Out.Mesh(mesh), one, 0, mesh.IndexCount, new Dictionary<string, object> { ["centre"] = new[] { c.X, c.Y, c.Z } });
            foreach (var b in IslandMesh.Blocks(IslandMesh.Chunks(map)))
            {
                float far = IslandMesh.Distance(b, Eye);
                if (far > IslandMesh.BlocksFrom(Desktop)) { if (Visible(b.Centre, b.Extents.Length()) && !IslandMesh.Lost(b.MaxHeight, far, Eye)) Ground(IslandMesh.Build(map, b), b.Centre); continue; }
                foreach (var c in b.Chunks)
                {
                    float d = IslandMesh.Distance(c, Eye);
                    if (!Visible(c.Centre, c.Extents.Length()) && d > 60 || IslandMesh.Lost(c.MaxHeight, d, Eye)) continue;
                    Ground(IslandMesh.Build(map, c, IslandMesh.LodFor(d, Desktop)), c.Centre);
                }
            }
            var sea = OceanMesh.Sector(Desktop); int id = Out.Mesh(sea);
            var sectors = Enumerable.Range(0, 8).Select(i => OceanMesh.SectorMatrix(i) * Matrix4x4.CreateTranslation(Eye.X, 0, Eye.Z)).ToArray();
            Out.Draw(Materials.Find("Ocean"), id, sectors, 0, sea.IndexCount);

            var box = new MeshData(8, 36, false);
            for (int i = 0; i < 8; i++) box.Positions[box.VertexCount++] = new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1);
            foreach (var q in new[] { (0, 1, 3, 2), (5, 4, 6, 7), (4, 0, 2, 6), (1, 5, 7, 3), (2, 3, 7, 6), (4, 5, 1, 0) }) box.Quad(q.Item1, q.Item2, q.Item3, q.Item4);
            Out.Draw(Materials.Find("Sky"), Out.Mesh(box), one, 0, box.IndexCount);
        }

        void Scenery()
        {
            var groups = new Dictionary<(string, int), List<Matrix4x4>>();
            foreach (var item in new Scenery().Items)
            {
                string name = Chum.Presentation.Scenery.ModelNow(item, World.Nodes);
                if (name == null) continue;
                var m = Model(name); if (m == null) continue;
                m.Bounds(out var lo, out var hi); float radius = Vector3.Distance(lo, hi) / 2 * item.Scale; var centre = Vector3.Transform((lo + hi) / 2, item.Matrix);
                int lod = Chum.Presentation.Scenery.LodFor(Vector3.Distance(Eye, centre), radius, item.DrawDistance, m.LodCount, Desktop);
                if (lod < 0 || !Visible(centre, radius) && Vector3.Distance(Eye, centre) > 40) continue;
                if (!groups.TryGetValue((name, lod), out var list)) groups[(name, lod)] = list = new List<Matrix4x4>();
                list.Add(item.Matrix);
            }
            foreach (var g in groups) Rigid(g.Key.Item1, g.Value, g.Key.Item2);
        }

        /// <summary>Roughly inside the view cone; generous, because shadows fall in from outside.</summary>
        public bool Visible(Vector3 centre, float radius)
        {
            var f = Vector3.Transform(Vector3.UnitZ, Gaze); var v = centre - Eye; float along = Vector3.Dot(v, f), side = MathF.Sqrt(MathF.Max(0, v.LengthSquared() - along * along));
            float t = MathF.Tan(Fov * MathF.PI / 360), half = MathF.Atan(t * MathF.Sqrt(1 + Aspect * Aspect));
            return along > -radius && side * MathF.Cos(half) - along * MathF.Sin(half) < radius + 6;
        }

        public void Finish()
        {
            World.Time = Now;
#if GORE
            if (gore != null) { Clouds = gore.Clouds; CloudCount = gore.CloudCount; }
#endif
            foreach (var m in World.Monsters.Values) if (AnimatorOf(m) != null) CreatureLights.Add(Look.Lights, m.Kind, m.Scale, m.Id, AnimatorOf(m), Now);
            Look.Update(World, Now, Eye, Clouds, Get("clouds", 1) > 0 ? CloudCount : 0);
            Island(); Scenery();
            Populate();
            foreach (var v in Look.Values) { var a = new float[v.Data.Length * 4]; for (int i = 0; i < v.Data.Length; i++) v.Data[i].CopyTo(a, i * 4); Out.Globals[v.Name] = a; }
            Out.Raw<Vector4>("_ChumSkyTex", Look.SkyPixels, Atmosphere.Width, Atmosphere.Height, 1, 4, "f4", false);
            foreach (var t in Materials.Shared) Out.Shared(t);
            int n = Materials.CloudNoiseSize;
            Out.Raw<byte>("_ChumCloudNoise", File.ReadAllBytes(Path.Combine(Out.Resources, Materials.CloudNoise + ".bytes")), n, n, n, 2, "u1", true);
            foreach (var pass in new[] { "Clouds", "Soften" }) Out.Bakes.Add(new Dictionary<string, object>
            {
                ["shader"] = Materials.CloudShader, ["pass"] = pass, ["size"] = new[] { Materials.CloudWidth(Desktop), Materials.CloudHeight(Desktop) }, ["target"] = pass == "Clouds" ? "_ChumCloudRaw" : "_ChumClouds", ["repeat"] = true, ["mips"] = pass != "Clouds",
                ["keywords"] = Desktop ? new[] { "CHUM_DESKTOP" } : Array.Empty<string>(), ["values"] = new Dictionary<string, float[]> { ["_ChumCloudDrift"] = new[] { Get("cloudx", CloudSeed.X), Get("cloudz", CloudSeed.Y), 0, 0 } },
            });
            var l = Look.LightDirection; var lc = Look.LightColor;
            var r = Out.Root;
            r["camera"] = new Dictionary<string, object> { ["position"] = new[] { Eye.X, Eye.Y, Eye.Z }, ["rotation"] = new[] { Gaze.X, Gaze.Y, Gaze.Z, Gaze.W }, ["fov"] = Fov, ["near"] = 0.03f, ["far"] = 3000f };
            r["time"] = Now;
            r["light"] = new Dictionary<string, object> { ["direction"] = new[] { l.X, l.Y, l.Z }, ["color"] = new[] { lc.X, lc.Y, lc.Z }, ["shadow"] = new Dictionary<string, object> { ["distance"] = Desktop ? 110f : 35f } };
            r["post"] = new Dictionary<string, object> { ["exposure"] = Get("exposure", Materials.Exposure), ["vignette"] = Materials.Vignette, ["bloom"] = new Dictionary<string, object> { ["threshold"] = Materials.BloomThreshold, ["intensity"] = Materials.BloomIntensity, ["scatter"] = Materials.BloomScatter } };
        }
    }
}
