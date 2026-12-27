using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Presentation;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Chum.Rendering
{
    /// <summary>Island ground, scenery, ocean, sky, fog, weather and their light, all driven from WorldState every frame. Also creates the ground and scenery colliders.</summary>
    public sealed class WorldView : MonoBehaviour
    {
        internal static WorldState Latest { get; private set; }
        internal static double Now { get; private set; }
        internal static Vector3 Eye { get; private set; }

        static readonly int skyId = Shader.PropertyToID("_ChumSkyTex");

        WorldLook look; int[] ids; Vector4[][] sent;
        Light sun; Texture2D sky; ushort[] skyHalf; int skyShown = -1;
        GroundView ground; SceneryView scenery; CloudView clouds;
        MeshFeed sea, box, motes, shafts, rain, foamMesh; readonly SeaFoam foam = new SeaFoam(); FxSim silent;
        readonly Matrix4x4[] turns = new Matrix4x4[8], sectors = new Matrix4x4[8]; readonly float[] headings = new float[8];
        BloodCloud[] spilled = Array.Empty<BloodCloud>(); int spilledCount; Camera known;

        public static WorldView Create(Transform parent) { var g = new GameObject("World"); g.transform.SetParent(parent, false); return g.AddComponent<WorldView>(); }

        /// <summary>The ground round the eye is there to be seen and stood on. Hold the fade until then.</summary>
        public bool Ready => ground != null && ground.Ready && scenery.Ready && Warmup.Done;
        /// <summary>For whoever waits for that, 0 .. 1.</summary>
        public float Progress => 0.85f * Warmup.Share + (ground != null && ground.Ready ? 0.10f : 0) + (scenery != null && scenery.Ready ? 0.05f : 0);

        void Awake()
        {
            bool desktop = ChumGraphics.Desktop; var endless = new Bounds(Vector3.zero, Vector3.one * 1e4f);
            look = new WorldLook(desktop) { Aside = true }; ids = new int[look.Values.Count]; sent = new Vector4[ids.Length][];
            for (int i = 0; i < ids.Length; i++) { ids[i] = Shader.PropertyToID(look.Values[i].Name); sent[i] = new Vector4[look.Values[i].Data.Length]; }

            sun = new GameObject("Sun or moon").AddComponent<Light>(); sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional; sun.shadows = desktop ? LightShadows.Soft : LightShadows.Hard; sun.useColorTemperature = false;
            RenderSettings.sun = sun; RenderSettings.skybox = null; RenderSettings.fog = false; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black; RenderSettings.reflectionIntensity = 0;

            sky = new Texture2D(Atmosphere.Width, Atmosphere.Height, GraphicsFormat.R16G16B16A16_SFloat, TextureCreationFlags.None) { name = "Sky", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            skyHalf = new ushort[Atmosphere.Width * Atmosphere.Height * 4]; Shader.SetGlobalTexture(skyId, sky);

            var wedge = OceanMesh.Sector(desktop); sea = new MeshFeed("Ocean", wedge, endless); double sin = 0, cos = 0;
            for (int i = 0; i < wedge.VertexCount; i++) { sin += wedge.Positions[i].X; cos += wedge.Positions[i].Z; }
            for (int i = 0; i < 8; i++) { turns[i] = OceanMesh.SectorMatrix(i).ToUnity(); var d = turns[i].MultiplyVector(new Vector3((float)sin, 0, (float)cos)); headings[i] = Mathf.Atan2(d.x, d.z); }

            box = new MeshFeed("Sky", Box(), endless);
            motes = new MeshFeed("Motes", Quads.Motes(Quads.MoteCount(desktop)), endless); shafts = new MeshFeed("Shafts", Quads.Shafts(Quads.ShaftCount(desktop)), endless); rain = new MeshFeed("Rain", Quads.Rain(Quads.RainCount(desktop)), endless);
            foamMesh = new MeshFeed("Foam");
            ground = new GroundView(transform, desktop); scenery = new SceneryView(transform, desktop); clouds = new CloudView(desktop);
            if (desktop) Picture();
        }

        void OnDestroy() { foreach (var m in new[] { sea, box, motes, shafts, rain, foamMesh }) m?.Destroy(); ground?.Destroy(); clouds?.Destroy(); if (sky != null) Destroy(sky); Latest = null; }

        static MeshData Box()
        {
            var m = new MeshData(8, 36, false);
            for (int i = 0; i < 8; i++) m.Positions[m.VertexCount++] = new System.Numerics.Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1);
            m.Quad(0, 1, 3, 2); m.Quad(5, 4, 6, 7); m.Quad(4, 0, 2, 6); m.Quad(1, 5, 7, 3); m.Quad(2, 3, 7, 6); m.Quad(4, 5, 1, 0); return m;
        }

        /// <summary>Bloom, tone curve and vignette, with the numbers the preview uses. Quest does its tone curve in the shaders.</summary>
        void Picture()
        {
            var v = new GameObject("Picture").AddComponent<Volume>(); v.transform.SetParent(transform, false); v.isGlobal = true; var p = v.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = p.Add<Bloom>(); bloom.threshold.Override(Materials.BloomThreshold); bloom.intensity.Override(Materials.BloomIntensity); bloom.scatter.Override(Materials.BloomScatter);
            p.Add<Tonemapping>().mode.Override(TonemappingMode.ACES); p.Add<Vignette>().intensity.Override(Materials.Vignette);
            p.Add<ColorAdjustments>().postExposure.Override(Mathf.Log(Materials.Exposure, 2));
        }

        void Adopt(Camera eye)
        {
            known = eye; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; eye.farClipPlane = Mathf.Max(eye.farClipPlane, 3000); eye.allowHDR = ChumGraphics.Desktop; eye.allowMSAA = true;
            var more = eye.GetUniversalAdditionalCameraData(); more.renderPostProcessing = ChumGraphics.Desktop; more.antialiasing = AntialiasingMode.None; more.renderShadows = true;
        }

        /// <summary>Tint the water with what the gore simulation spilled.</summary>
        public void SetBlood(BloodCloud[] clouds, int count) { spilled = clouds; spilledCount = count; }

        /// <summary>Call every frame before rendering. now is IClientSession.RenderTime.</summary>
        public void Render(WorldState world, double now, Camera eye)
        {
            if (known != eye) Adopt(eye);
            float dt = Time.deltaTime; bool desktop = ChumGraphics.Desktop; var at = eye.transform.position; var from = at.ToNumerics(); Latest = world; Now = now; Eye = at;
            var view = new ViewCone(eye);
            Warmup.Step(transform, at, eye.transform.forward);

            var fx = FxView.Current; if (fx != null) fx.Step(world, now, dt);
            foreach (var body in CreatureView.All) if (body.Animator is IMonsterAnimator m) CreatureLights.Add(look.Lights, body.Kind, body.transform.localScale.x, body.GetHashCode() & 1023, m, now);
            look.Update(world, now, from, spilled, spilledCount);
            Send();

            clouds.Step(look, world, dt);
            ground.Step(at, view);
            scenery.Step(world.Nodes, at, view);

            int n = 0; for (int i = 0; i < 8; i++) if (view.SeesHeading(headings[i], Mathf.PI / 8)) sectors[n++] = Matrix4x4.Translate(new Vector3(at.x, 0, at.z)) * turns[i];
            var everywhere = new Bounds(at, Vector3.one * 6000);
            if (n > 0) Graphics.RenderMeshInstanced(new RenderParams(ChumMaterials.Get("Ocean")) { worldBounds = everywhere, receiveShadows = true }, sea.Mesh, 0, sectors, n);
            Graphics.RenderMesh(new RenderParams(ChumMaterials.Get("Sky")) { worldBounds = everywhere }, box.Mesh, 0, Matrix4x4.identity);

            foam.Build(world, fx != null ? fx.Sim : silent ??= new FxSim(desktop), from); if (Warmup.Air) foamMesh.Prime(new MeshData(foam.Mesh.Positions.Length, foam.Mesh.Indices.Length, false, false, 1), "Foam", everywhere); foamMesh.Upload(foam.Mesh, everywhere); foamMesh.Draw("Foam");
            if (fx != null) fx.Draw(world, look, at);
            bool wet = at.y < OceanWaves.Height(at.x, at.z, now, world.Storm01);
            if (wet || Warmup.Air) { motes.Draw("Motes"); shafts.Draw("Shafts"); }
            if (!wet && world.Storm01 > 0.4f || Warmup.Air) rain.Draw("Rain");
        }

        void Send()
        {
            for (int i = 0; i < ids.Length; i++)
            {
                var v = look.Values[i]; var to = sent[i];
                for (int k = 0; k < to.Length; k++) to[k] = v.Data[k].ToUnity4();
                if (v.IsArray) Shader.SetGlobalVectorArray(ids[i], to); else Shader.SetGlobalVector(ids[i], to[0]);
            }
            var c = look.LightColor; float power = Mathf.Max(c.X, Mathf.Max(c.Y, c.Z));
            sun.enabled = power > 1e-4f; if (sun.enabled) { sun.intensity = power; sun.color = new Color(c.X / power, c.Y / power, c.Z / power).gamma; }
            sun.transform.rotation = Quaternion.LookRotation(-look.LightDirection.ToUnity());
            if (look.SkyVersion == skyShown) return;
            skyShown = look.SkyVersion; var p = look.SkyPixels;
            for (int i = 0, o = 0; i < p.Length; i++) { skyHalf[o++] = Mathf.FloatToHalf(p[i].X); skyHalf[o++] = Mathf.FloatToHalf(p[i].Y); skyHalf[o++] = Mathf.FloatToHalf(p[i].Z); skyHalf[o++] = Mathf.FloatToHalf(p[i].W); }
            sky.SetPixelData(skyHalf, 0); sky.Apply(false);
        }
    }

    /// <summary>A round, slightly generous view cone: cheap to test, and the same for both eyes.</summary>
    readonly struct ViewCone
    {
        readonly Vector3 eye, ahead; readonly float cos, sin, spread, heading; readonly bool all;

        public ViewCone(Camera c)
        {
            eye = c.transform.position; ahead = c.transform.forward; float t = Mathf.Tan(c.fieldOfView * Mathf.Deg2Rad / 2);
            float half = Mathf.Atan(t * Mathf.Sqrt(1 + c.aspect * c.aspect)) + (c.stereoEnabled ? 0.16f : 0.02f); half = Mathf.Min(half, 1.45f);      // headset frusta lean outwards
            cos = Mathf.Cos(half); sin = Mathf.Sin(half);
            float pitch = Mathf.Asin(Mathf.Clamp(Mathf.Abs(ahead.y), 0, 1)); all = pitch + half > 1.4f; spread = all ? Mathf.PI : Mathf.Asin(Mathf.Min(1, sin / Mathf.Cos(pitch))); heading = Mathf.Atan2(ahead.x, ahead.z);
        }

        public bool Sees(Vector3 centre, float radius)
        {
            var v = centre - eye; float along = Vector3.Dot(v, ahead), side = Mathf.Sqrt(Mathf.Max(0, v.sqrMagnitude - along * along));
            return along > -radius && side * cos - along * sin < radius;
        }

        public bool SeesHeading(float centre, float half) => all || Mathf.Abs(Mathf.DeltaAngle(centre * Mathf.Rad2Deg, heading * Mathf.Rad2Deg)) * Mathf.Deg2Rad < spread + half + 0.05f;
    }

    /// <summary>The clouds are painted into a sky map a slice at a time; a finished map replaces the last one.</summary>
    sealed class CloudView
    {
        static readonly int cloudsId = Shader.PropertyToID("_ChumClouds"), rawId = Shader.PropertyToID("_ChumCloudRaw"), driftId = Shader.PropertyToID("_ChumCloudDrift");
        readonly int width, height, slices; readonly RenderTexture[] maps = new RenderTexture[2]; readonly RenderTexture raw; readonly Material paint; readonly CommandBuffer todo = new CommandBuffer { name = "Clouds" };
        int back, slice, painted; bool any; Vector2 drift = new Vector2(3, 7);

        public CloudView(bool desktop)
        {
            width = Materials.CloudWidth(desktop); height = Materials.CloudHeight(desktop); slices = desktop ? 24 : 48;
            var shader = Shader.Find(Materials.CloudShader); if (shader == null) { Debug.LogError("The shader " + Materials.CloudShader + " is missing from the build: no clouds."); return; }
            paint = new Material(shader);
            raw = new RenderTexture(new RenderTextureDescriptor(width, height, GraphicsFormat.R16G16B16A16_SFloat, 0)) { name = "Clouds unfiltered", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; raw.Create(); paint.SetTexture(rawId, raw);
            for (int i = 0; i < 2; i++)
            {
                maps[i] = new RenderTexture(new RenderTextureDescriptor(width, height, GraphicsFormat.R16G16B16A16_SFloat, 0) { useMipMap = true, autoGenerateMips = false }) { name = "Clouds " + i, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
                maps[i].Create();
            }
        }

        public void Step(WorldLook look, WorldState w, float dt)
        {
            if (paint == null) return;
            // Kilometres: high wind outruns the wind on the water.
            drift -= new Vector2(Mathf.Sin(w.WindHeading), Mathf.Cos(w.WindHeading)) * ((3 + w.WindSpeed * 1.6f) * dt / 1000);
            // Time or weather jumped: the old map shows another time of day, so the whole new one is painted in this one frame.
            if (look.CloudVersion != painted) { painted = look.CloudVersion; any = false; slice = 0; }
            int first = slice, last = any ? slice + 1 : slices;
            if (slice == 0) paint.SetVector(driftId, new Vector4(drift.x, drift.y, 0, 0));
            todo.Clear(); todo.SetRenderTarget(raw); float wide = (float)width / slices;
            for (int i = first; i < last; i++) { todo.EnableScissorRect(new Rect(Mathf.Floor(i * wide), 0, Mathf.Ceil(wide) + 1, height)); todo.DrawProcedural(Matrix4x4.identity, paint, 0, MeshTopology.Triangles, 3); }
            todo.DisableScissorRect();
            // The march is dithered; once the map is whole, a small filter takes the dots out before anybody sees them.
            if (last == slices) { todo.SetRenderTarget(maps[back], 0); todo.DrawProcedural(Matrix4x4.identity, paint, 1, MeshTopology.Triangles, 3); todo.GenerateMips(maps[back]); }
            Graphics.ExecuteCommandBuffer(todo); slice = last % slices;
            if (slice == 0) { Shader.SetGlobalTexture(cloudsId, maps[back]); back = 1 - back; any = true; }
        }

        public void Destroy() { foreach (var m in maps) if (m != null) { m.Release(); UnityEngine.Object.Destroy(m); } if (raw != null) { raw.Release(); UnityEngine.Object.Destroy(raw); } todo.Release(); if (paint != null) UnityEngine.Object.Destroy(paint); }
    }

    /// <summary>The island in tiles: built off the main thread, finer near the eye, solid within arm's reach of the player. Far away sixteen of them are one block.</summary>
    sealed class GroundView
    {
        const float SolidWithin = 40, SolidUntil = 64;
        sealed class Tile { public IslandMesh.Chunk Chunk; public GameObject Go, Solid; public MeshFeed Feed, SolidMesh; public int Shown = -1; public bool SolidBusy; public Bounds Box; public MeshRenderer Face; public Far Far; }
        sealed class Far { public IslandMesh.Block Block; public GameObject Go; public MeshRenderer Face; public MeshFeed Feed; public readonly List<Tile> Tiles = new List<Tile>(); public Bounds Box; public bool One, Near; }
        sealed class Job { public Far Far; public Tile Tile; public int Lod; public bool Solid; public Task<MeshData> Work; public Task Baking; }

        readonly Transform root; readonly bool desktop; readonly Task<(IslandMesh.Chunk[] chunks, ushort[] heights)> loading;
        readonly Job[] jobs; Tile[] tiles; Far[] fars; Texture2D heights;
        public bool Ready { get; private set; }

        public GroundView(Transform root, bool desktop)
        {
            this.root = root; this.desktop = desktop; jobs = new Job[desktop ? 3 : 2];
            loading = Task.Run(() =>
            {
                var map = WorldMap.Shared; var half = new ushort[map.Height.Length * 2];
                for (int i = 0; i < map.Height.Length; i++) { half[2 * i] = Mathf.FloatToHalf(map.Height[i].X); half[2 * i + 1] = Mathf.FloatToHalf(map.Height[i].Y); }
                return (IslandMesh.Chunks(map), half);
            });
        }

        void Begin()
        {
            var (chunks, half) = loading.Result;         // rethrows what went wrong on the other thread
            heights = new Texture2D(WorldMap.Size, WorldMap.Size, GraphicsFormat.R16G16_SFloat, TextureCreationFlags.None) { name = "Sea floor", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            heights.SetPixelData(half, 0); heights.Apply(false, true); Shader.SetGlobalTexture("_ChumHeightMap", heights);
            tiles = new Tile[chunks.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                var c = chunks[i]; var t = tiles[i] = new Tile { Chunk = c, Box = new Bounds(c.Centre.ToUnity(), c.Extents.ToUnity() * 2) };
                t.Go = Piece($"Ground {c.X} {c.Z}", out t.Face);
            }
            var blocks = IslandMesh.Blocks(chunks); fars = new Far[blocks.Length];
            for (int i = 0; i < fars.Length; i++)
            {
                var b = blocks[i]; var f = fars[i] = new Far { Block = b, Box = new Bounds(b.Centre.ToUnity(), b.Extents.ToUnity() * 2) }; f.Go = Piece("Ground from afar " + i, out f.Face); f.Face.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var t in tiles) foreach (var c in b.Chunks) if (t.Chunk.X == c.X && t.Chunk.Z == c.Z) { t.Far = f; f.Tiles.Add(t); }
            }
        }

        GameObject Piece(string name, out MeshRenderer face)
        {
            var g = new GameObject(name); g.transform.SetParent(root, false); g.AddComponent<MeshFilter>(); face = g.AddComponent<MeshRenderer>(); face.sharedMaterial = ChumMaterials.Get("Terrain"); face.enabled = false;
            face.lightProbeUsage = LightProbeUsage.Off; face.reflectionProbeUsage = ReflectionProbeUsage.Off; return g;
        }

        static void Show(MeshRenderer face, bool on) { if (face.enabled != on) face.enabled = on; }

        public void Step(Vector3 eye, in ViewCone view)
        {
            if (tiles == null) { if (!loading.IsCompleted) return; Begin(); }
            for (int i = 0; i < jobs.Length; i++) if (jobs[i] != null && Finish(jobs[i])) jobs[i] = null;

            var from = eye.ToNumerics(); Tile best = null; Far bestFar = null; float bestScore = float.MaxValue, limit = IslandMesh.BlocksFrom(desktop); int bestLod = 0; bool bestSolid = false, near = true;
            foreach (var f in fars)
            {
                float d = IslandMesh.Distance(f.Block, from); bool built = f.Feed != null, whole = true; foreach (var t in f.Tiles) whole &= t.Shown >= 0;
                // Its tiles are made while it still stands in for them, so that nothing is missing when they take over.
                f.Near = d < limit * 1.15f; f.One = built && (!whole || d > (f.One ? limit : limit * 1.05f)); Show(f.Face, f.One && f.Feed.Any && !IslandMesh.Lost(f.Block.MaxHeight, d, from));
                if (built) continue;
                near = false; if (Busy(f)) continue; float score = d + 45 + (view.Sees(f.Box.center, 80) ? 0 : 25); if (score < bestScore) { bestScore = score; bestFar = f; }
            }
            foreach (var t in tiles)
            {
                float d = IslandMesh.Distance(t.Chunk, from); bool solid = d < SolidWithin && t.Solid == null; Show(t.Face, !t.Far.One && t.Shown >= 0 && t.Feed.Any && !IslandMesh.Lost(t.Chunk.MaxHeight, d, from));
                if (!t.Far.Near && t.Solid == null) continue;
                if (t.Solid != null && !t.SolidBusy && d > SolidUntil) { UnityEngine.Object.Destroy(t.Solid); t.SolidMesh.Destroy(); t.Solid = null; t.SolidMesh = null; }
                int lod = IslandMesh.LodFor(d, desktop); if (t.Shown >= 0 && (IslandMesh.LodFor(d * 0.93f, desktop) == t.Shown || IslandMesh.LodFor(d * 1.07f, desktop) == t.Shown)) lod = t.Shown;
                if (d < 8 && t.Solid == null || d < 90 && t.Shown < 0) near = false;
                if (!solid && lod == t.Shown || Busy(t)) continue;
                // What is missing altogether comes before what is only too coarse; what one looks at before what is behind.
                float score = d + (t.Shown < 0 ? 0 : 60) + (view.Sees(t.Box.center, 24) ? 0 : 25) - (solid ? 30 : 0);
                if (score < bestScore) { bestScore = score; best = t; bestFar = null; bestLod = solid ? 0 : lod; bestSolid = solid; }
            }
            Ready = near;
            if (best == null && bestFar == null) return;
            for (int i = 0; i < jobs.Length; i++)
            {
                if (jobs[i] != null) continue;
                if (bestFar != null) { var block = bestFar.Block; jobs[i] = new Job { Far = bestFar, Work = Task.Run(() => IslandMesh.Build(WorldMap.Shared, block)) }; return; }
                var chunk = best.Chunk; int detail = bestLod; if (bestSolid) best.SolidBusy = true;
                jobs[i] = new Job { Tile = best, Lod = bestLod, Solid = bestSolid, Work = Task.Run(() => IslandMesh.Build(WorldMap.Shared, chunk, detail)) }; return;
            }
        }

        bool Busy(Tile t) { foreach (var j in jobs) if (j != null && j.Tile == t) return true; return false; }
        bool Busy(Far f) { foreach (var j in jobs) if (j != null && j.Far == f) return true; return false; }

        bool Finish(Job j)
        {
            if (!j.Work.IsCompleted) return false;
            if (j.Far != null) { var f = j.Far; f.Feed = new MeshFeed(f.Go.name, j.Work.Result, f.Box); f.Go.GetComponent<MeshFilter>().sharedMesh = f.Feed.Mesh; return true; }
            var t = j.Tile;
            if (!j.Solid) { t.Feed ??= new MeshFeed(t.Go.name, false); t.Feed.Upload(j.Work.Result, t.Box); t.Go.GetComponent<MeshFilter>().sharedMesh = t.Feed.Mesh; t.Shown = j.Lod; return true; }
            if (j.Baking == null)
            {
                // Cooking takes milliseconds, so it happens over there; the collider then finds it done.
                t.SolidMesh = new MeshFeed(t.Go.name + " solid", false); t.SolidMesh.Upload(j.Work.Result, t.Box);
                if (!t.SolidMesh.Any) { t.Solid = new GameObject("Solid"); t.Solid.transform.SetParent(t.Go.transform, false); t.SolidBusy = false; return true; }
                var id = t.SolidMesh.Mesh.GetInstanceID(); j.Baking = Task.Run(() => Physics.BakeMesh(id, false)); return false;
            }
            if (!j.Baking.IsCompleted) return false;
            t.Solid = new GameObject("Solid") { layer = Layers.Locomotion }; t.Solid.transform.SetParent(t.Go.transform, false); t.Solid.AddComponent<MeshCollider>().sharedMesh = t.SolidMesh.Mesh; t.SolidBusy = false; return true;
        }

        public void Destroy() { if (tiles != null) foreach (var t in tiles) { t.Feed?.Destroy(); t.SolidMesh?.Destroy(); } if (fars != null) foreach (var f in fars) f.Feed?.Destroy(); if (heights != null) UnityEngine.Object.Destroy(heights); }
    }

    /// <summary>Palms, rocks, ferns, wrecks, coral: one draw call per model and level of detail. Solid things get their collider when the player comes near.</summary>
    sealed class SceneryView
    {
        const float SolidWithin = 32, SolidUntil = 45, ShakeFor = 0.45f, ShadowsFrom = 40;
        sealed class Model { public Stamp[] Lods; public Vector3 Centre, Size; public float Radius; public Matrix4x4[][] At; public int[] Count; }
        struct Thing { public Model Whole, Spent; public string WholeName, SpentName; public Matrix4x4 Matrix; public float Scale, Far, Health, ShookAt; public int Node; public PropCollider Collider; public GameObject Solid; public bool SolidSpent; }

        readonly Transform root; readonly bool desktop; readonly Task<Scenery> loading; Thing[] things; Model[] models; int slice;
        public bool Ready => things != null;

        public SceneryView(Transform root, bool desktop) { this.root = root; this.desktop = desktop; loading = Task.Run(() => new Scenery()); }

        void Begin()
        {
            var items = loading.Result.Items; var known = new System.Collections.Generic.Dictionary<string, Model>(); things = new Thing[items.Length];
            Model Of(string name)
            {
                if (string.IsNullOrEmpty(name)) return null; if (known.TryGetValue(name, out var m)) return m;
                var info = ModelLibrary.Info(name); if (info == null) return known[name] = null;
                m = new Model { Lods = Stamp.Of(name), Centre = info.Bounds.center, Size = info.Bounds.size, Radius = info.Bounds.extents.magnitude }; m.Count = new int[m.Lods.Length]; m.At = new Matrix4x4[m.Lods.Length][];
                for (int i = 0; i < m.At.Length; i++) m.At[i] = new Matrix4x4[16];
                return known[name] = m;
            }
            for (int i = 0; i < items.Length; i++)
            {
                ref readonly var it = ref items[i];
                things[i] = new Thing { Whole = Of(it.Model), Spent = Of(it.Spent), WholeName = it.Model, SpentName = it.Spent, Matrix = it.Matrix.ToUnity(), Scale = it.Scale, Far = it.DrawDistance, Node = it.Node, Collider = it.Collider, Health = 1, ShookAt = -10 };
            }
            var list = new System.Collections.Generic.List<Model>(); foreach (var m in known.Values) if (m != null) list.Add(m); models = list.ToArray();
        }

        public void Step(NodeState[] nodes, Vector3 eye, in ViewCone view)
        {
            if (things == null) { if (!loading.IsCompleted) return; Begin(); }
            foreach (var m in models) for (int i = 0; i < m.Count.Length; i++) m.Count[i] = 0;
            float time = Time.time; const int slices = 16; slice = (slice + 1) % slices;
            for (int i = 0; i < things.Length; i++)
            {
                ref var t = ref things[i]; bool spent = false;
                if (t.Node >= 0 && t.Node < nodes.Length)
                {
                    float h = nodes[t.Node].Health01; if (h < t.Health - 0.001f) t.ShookAt = time; t.Health = h; spent = h <= 0;
                }
                var m = spent ? t.Spent : t.Whole;
                if (i % slices == slice) Touch(ref t, m, spent, eye);
                if (m == null || m.Lods.Length == 0) continue;
                var centre = t.Matrix.MultiplyPoint3x4(m.Centre); float radius = m.Radius * t.Scale, away = Vector3.Distance(eye, centre);
                int lod = Scenery.LodFor(away, radius, t.Far, m.Lods.Length, desktop); if (lod < 0 || away > ShadowsFrom && !view.Sees(centre, radius + 1)) continue;
                var at = t.Matrix; float u = (time - t.ShookAt) / ShakeFor;
                if (u < 1) { float k = 2.6f * (1 - u); at *= Matrix4x4.Rotate(Quaternion.Euler(k * Mathf.Sin(u * 31), 0, k * Mathf.Cos(u * 27 + 1))); }
                ref var list = ref m.At[lod]; ref int n = ref m.Count[lod]; if (n == list.Length) Array.Resize(ref list, n * 2); list[n++] = at;
            }
            var everywhere = new Bounds(eye, Vector3.one * 3000);
            foreach (var m in models) for (int lod = 0; lod < m.Lods.Length; lod++) m.Lods[lod].Draw(m.At[lod], m.Count[lod], everywhere);
        }

        void Touch(ref Thing t, Model m, bool spent, Vector3 eye)
        {
            if (t.Collider == PropCollider.None) return;
            float away = Vector3.Distance(eye, t.Matrix.GetColumn(3)) - (m != null ? m.Radius * t.Scale : 0);
            if (t.Solid != null && (away > SolidUntil || spent != t.SolidSpent)) { UnityEngine.Object.Destroy(t.Solid); t.Solid = null; }
            if (t.Solid != null || m == null || away > SolidWithin) return;
            string name = spent ? t.SpentName : t.WholeName; var g = t.Solid = new GameObject(name + " solid") { layer = Layers.Locomotion }; t.SolidSpent = spent;
            g.transform.SetParent(root, false); g.transform.SetPositionAndRotation(t.Matrix.GetColumn(3), t.Matrix.rotation); g.transform.localScale = t.Matrix.lossyScale;
            var hull = ModelLibrary.CollisionMesh(name);
            if (hull != null) g.AddComponent<MeshCollider>().sharedMesh = hull;
            else if (t.Collider == PropCollider.Capsule) { var c = g.AddComponent<CapsuleCollider>(); c.center = m.Centre; c.height = m.Size.y; c.radius = Mathf.Min(0.18f, Mathf.Min(m.Size.x, m.Size.z) / 2); }
            else { var b = g.AddComponent<BoxCollider>(); b.center = m.Centre; b.size = m.Size; }
        }
    }
}
