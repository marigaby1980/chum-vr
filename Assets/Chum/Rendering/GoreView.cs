using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>Draws a GoreSim: droplets, chunks, splats, guts, and blood in the water.</summary>
    public sealed class GoreView : MonoBehaviour
    {
        const int ChunksPerMesh = 128;
        static readonly int chunkId = Shader.PropertyToID("_Chunk"), hingeId = Shader.PropertyToID("_Hinge"), bendId = Shader.PropertyToID("_Bend");

        sealed class Kind { public Stamp Stamp; public int Count; public readonly Matrix4x4[] At = new Matrix4x4[ChunksPerMesh]; public readonly Vector4[] Look = new Vector4[ChunksPerMesh], Hinge = new Vector4[ChunksPerMesh], Bend = new Vector4[ChunksPerMesh]; public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            public void Draw(in Bounds where) { Block.SetVectorArray(chunkId, Look); Block.SetVectorArray(hingeId, Hinge); Block.SetVectorArray(bendId, Bend); Stamp.Draw(At, Count, where, 0, Block); } }

        readonly GorePiece[] pieces = new GorePiece[GoreMeshes.MostPieces]; Kind[] kinds; Quads quads; MeshData guts, stains; MeshFeed blood, splats, ropes, ink; GoreWorld ground;

        public static GoreView Create(Transform parent) { var g = new GameObject("Gore"); g.transform.SetParent(parent, false); return g.AddComponent<GoreView>(); }

        void Awake()
        {
            quads = new Quads(ChumGraphics.Desktop ? 4000 : 1200); blood = new MeshFeed("Blood"); splats = new MeshFeed("Splats"); ropes = new MeshFeed("Guts"); ink = new MeshFeed("Blood in the water");
            kinds = new Kind[GoreMeshes.Names.Length];
            for (int i = 0; i < kinds.Length; i++) { var lods = Stamp.Of(GoreMeshes.Names[i]); kinds[i] = new Kind { Stamp = lods.Length > 0 ? lods[0] : null }; }
        }

        void OnDestroy() { blood?.Destroy(); splats?.Destroy(); ropes?.Destroy(); ink?.Destroy(); }

        /// <summary>All that a death throws about, once, while it is still dark.</summary>
        void Prime(GoreSim sim, in Bounds everywhere)
        {
            var drops = new Quads(quads.Max).Mesh; blood.Prime(drops, "Blood", everywhere, ChumGraphics.Desktop); ink.Prime(new Quads(quads.Max).Mesh, "Ink", everywhere);
            splats.Prime(GoreDraw.NewSplats(sim.Splats.Length), "Splat", everywhere); ropes.Prime(GoreDraw.NewGuts(sim), "Guts", everywhere, ChumGraphics.Desktop);
            foreach (var k in kinds) { if (k.Stamp == null) continue; k.At[0] = Matrix4x4.TRS(WorldView.Eye + Vector3.up * 0.5f, Quaternion.identity, Vector3.one * 0.002f); k.Count = 1; k.Draw(everywhere); }
        }

        /// <summary>Call every frame after sim.Update.</summary>
        public void Draw(GoreSim sim)
        {
            var everywhere = new Bounds(WorldView.Eye, Vector3.one * 600);
            if (Warmup.Air) Prime(sim, everywhere);
            GoreDraw.Droplets(sim.Droplets, sim.DropletCount, quads); blood.Upload(quads.Mesh, everywhere); blood.Draw("Blood", ChumGraphics.Desktop);

            if (WorldView.Latest != null)
            {
                ground ??= new GoreWorld(WorldView.Latest); ground.State = WorldView.Latest; ground.Time = WorldView.Now;
                stains ??= GoreDraw.NewSplats(sim.Splats.Length); GoreDraw.Splats(sim.Splats, sim.SplatCount, ground, stains); splats.Upload(stains, everywhere); splats.Draw("Splat");
            }

            if (sim.GutCount + sim.SinewCount > 0) { guts ??= GoreDraw.NewGuts(sim); GoreDraw.Guts(sim, guts); ropes.Upload(guts, everywhere); ropes.Draw("Guts", ChumGraphics.Desktop); }
            if (sim.Ink.StrandCount > 0) { quads.Clear(); sim.Ink.Build(quads); ink.Upload(quads.Mesh, everywhere); ink.Draw("Ink"); }

            foreach (var k in kinds) k.Count = 0;
            for (int i = 0; i < sim.ChunkCount; i++)
            {
                ref readonly var c = ref sim.Chunks[i]; if ((uint)c.Mesh >= (uint)kinds.Length) continue;
                var look = GoreDraw.Look(c).ToUnity4();
                for (int p = 0, n = GoreDraw.Pieces(c, sim.Limbs.Poses, pieces); p < n; p++)
                {
                    var k = kinds[pieces[p].Mesh]; if (k.Stamp == null || k.Count == ChunksPerMesh) continue;
                    k.At[k.Count] = pieces[p].At.ToUnity(); k.Hinge[k.Count] = pieces[p].Hinge.ToUnity4(); k.Bend[k.Count] = pieces[p].Bend.ToUnity4(); k.Look[k.Count++] = look;
                }
            }
            foreach (var k in kinds) if (k.Count > 0) k.Draw(everywhere);
        }
    }
}
