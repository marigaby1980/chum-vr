using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>Draws a GoreSim: droplets, chunks, splats, guts.</summary>
    public sealed class GoreView : MonoBehaviour
    {
        const int ChunksPerMesh = 128;
        static readonly int chunkId = Shader.PropertyToID("_Chunk");

        sealed class Kind { public Stamp Stamp; public int Count; public readonly Matrix4x4[] At = new Matrix4x4[ChunksPerMesh]; public readonly Vector4[] Look = new Vector4[ChunksPerMesh]; public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock(); }

        Kind[] kinds; Quads quads; MeshData guts; MeshFeed blood, splats, ropes; GoreWorld ground;

        public static GoreView Create(Transform parent) { var g = new GameObject("Gore"); g.transform.SetParent(parent, false); return g.AddComponent<GoreView>(); }

        void Awake()
        {
            quads = new Quads(ChumGraphics.Desktop ? 4000 : 1200); blood = new MeshFeed("Blood"); splats = new MeshFeed("Splats"); ropes = new MeshFeed("Guts");
            kinds = new Kind[GoreMeshes.Names.Length];
            for (int i = 0; i < kinds.Length; i++) { var lods = Stamp.Of(GoreMeshes.Names[i]); kinds[i] = new Kind { Stamp = lods.Length > 0 ? lods[0] : null }; }
        }

        void OnDestroy() { blood?.Destroy(); splats?.Destroy(); ropes?.Destroy(); }

        /// <summary>Call every frame after sim.Update.</summary>
        public void Draw(GoreSim sim)
        {
            var everywhere = new Bounds(WorldView.Eye, Vector3.one * 600);
            GoreDraw.Droplets(sim.Droplets, sim.DropletCount, quads); blood.Upload(quads.Mesh, everywhere); blood.Draw("Blood", ChumGraphics.Desktop);

            if (WorldView.Latest != null)
            {
                ground ??= new GoreWorld(WorldView.Latest); ground.State = WorldView.Latest; ground.Time = WorldView.Now;
                GoreDraw.Splats(sim.Splats, sim.SplatCount, ground, quads); splats.Upload(quads.Mesh, everywhere); splats.Draw("Splat");
            }

            if (sim.GutCount > 0)
            {
                if (guts == null || guts.Positions.Length < sim.GutPoints.Length * (Tubes.GutSides + 1)) guts = Tubes.NewGuts(sim.GutPoints.Length);
                GoreDraw.Guts(sim.GutPoints, sim.Guts, sim.GutCount, guts); ropes.Upload(guts, everywhere); ropes.Draw("Guts", ChumGraphics.Desktop);
            }

            foreach (var k in kinds) k.Count = 0;
            for (int i = 0; i < sim.ChunkCount; i++)
            {
                ref readonly var c = ref sim.Chunks[i]; if ((uint)c.Mesh >= (uint)kinds.Length) continue;
                var k = kinds[c.Mesh]; if (k.Stamp == null || k.Count == ChunksPerMesh) continue;
                k.At[k.Count] = GoreDraw.Place(c).ToUnity(); k.Look[k.Count++] = GoreDraw.Look(c).ToUnity4();
            }
            foreach (var k in kinds)
            {
                if (k.Count == 0) continue;
                k.Block.SetVectorArray(chunkId, k.Look); k.Stamp.Draw(k.At, k.Count, everywhere, 0, k.Block);
            }
        }
    }
}
