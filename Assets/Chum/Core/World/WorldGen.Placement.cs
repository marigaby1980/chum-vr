using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    public static partial class WorldGen
    {
        /// <summary>Everything that can be gathered. WorldState.Nodes runs parallel to this list.</summary>
        public static IReadOnlyList<NodePlacement> Nodes => Layout.Nodes;
        /// <summary>Scenery. Does not change and is not replicated.</summary>
        public static IReadOnlyList<PropPlacement> Props => Layout.Props;
        public static IReadOnlyList<Landmark> Landmarks => Layout.Landmarks;

        /// <summary>The cold fire ring waiting at the camp; the server puts a real, unlit campfire here.</summary>
        public static Vector3 CampFire => new Vector3(-3.5f, Height(-3.5f, -79.5f), -79.5f);
        /// <summary>Centre of the crater, where the Idol waits.</summary>
        public static Vector3 IdolPosition => new Vector3((float)PeakX, Height((float)PeakX, (float)PeakZ), (float)PeakZ);

        /// <summary>Built once, on first use, by the type initialiser: the runtime makes that safe from any thread.</summary>
        static class Layout
        {
            internal static readonly NodePlacement[] Nodes;
            internal static readonly PropPlacement[] Props;
            internal static readonly Landmark[] Landmarks;

            static Layout()
            {
                var b = new LayoutBuilder();
                b.Build();
                Nodes = b.Nodes.ToArray(); Props = b.Props.ToArray();
                Landmarks = new[]
                {
                    Mark("Camp Beach", 0, -84, 22), Mark("The Lagoon", 0, -112, 40), Mark("The Peak", 8, 48, 34), Mark("East Cliffs", 84, 5, 40),
                    Mark("West Flats", -88, -8, 40), Mark("Hidden Cove", -50, 52, 22), Mark("The Marigold", 250, -130, 45),
                    Mark("Bone Reef", -170, -300, 40), Mark("The Stacks", -300, 190, 45),
                };
            }

            static Landmark Mark(string name, float x, float z, float radius) => new Landmark { Name = name, Position = new Vector3(x, MathF.Max(0, Height(x, z)), z), Radius = radius };
        }

        /// <summary>
        /// Composes the island: groves you can swing through, fern hollows, a dressed cliff line, reefs, the camp. Hand-placed
        /// spots first, then seeded scattering that fills in around them.
        /// </summary>
        sealed class LayoutBuilder
        {
            public readonly List<NodePlacement> Nodes = new List<NodePlacement>(300);
            public readonly List<PropPlacement> Props = new List<PropPlacement>(1000);
            Rng rng = new Rng(20260714);

            // Spacing: one list of discs, bucketed into 8 m squares over the whole map.
            const int GridSize = 110; const double GridCell = 8;
            readonly int[] heads = NewHeads();
            readonly List<Disc> discs = new List<Disc>(1000);
            struct Disc { public double X, Z, R; public int Kind, Next; }

            static int[] NewHeads() { var h = new int[GridSize * GridSize]; for (int i = 0; i < h.Length; i++) h[i] = -1; return h; }
            static int Bucket(double x, double z) => Math.Clamp((int)(x / GridCell + GridSize / 2), 0, GridSize - 1) + GridSize * Math.Clamp((int)(z / GridCell + GridSize / 2), 0, GridSize - 1);

            void Occupy(double x, double z, double r, int kind)
            {
                int b = Bucket(x, z);
                discs.Add(new Disc { X = x, Z = z, R = r, Kind = kind, Next = heads[b] }); heads[b] = discs.Count - 1;
            }

            /// <summary>Is there room for something of radius r, keeping 'gap' between centres of its own kind?</summary>
            bool Free(double x, double z, double r, int kind, double gap)
            {
                for (int gz = -1; gz <= 1; gz++)
                    for (int gx = -1; gx <= 1; gx++)
                        for (int i = heads[Bucket(x + gx * GridCell, z + gz * GridCell)]; i >= 0; i = discs[i].Next)
                        {
                            var d = discs[i];
                            double dx = d.X - x, dz = d.Z - z, need = d.Kind == kind ? Math.Max(gap, d.R + r) : d.R + r;
                            if (dx * dx + dz * dz < need * need) return false;
                        }
                return true;
            }

            struct Spot { public double X, Z, H, Slope; public Masks M; }

            static Spot Look(double x, double z)
            {
                var s = new Spot { X = x, Z = z };
                s.H = Evaluate(x, z, out s.M);
                double sx = Evaluate(x + 0.7, z, out _) - s.H, sz = Evaluate(x, z + 0.7, out _) - s.H;
                s.Slope = Math.Sqrt(sx * sx + sz * sz) / 0.7;
                return s;
            }

            bool Dart(double cx, double cz, double rx, double rz, out Spot s)
            {
                double u, v;
                do { u = rng.Next01d() * 2 - 1; v = rng.Next01d() * 2 - 1; } while (u * u + v * v > 1);
                s = Look(cx + u * rx, cz + v * rz);
                return true;
            }

            static bool InCamp(double x, double z) { double dx = (x + 1) / 13, dz = (z + 81) / 9.5; return dx * dx + dz * dz < 1; }

            // ---------------------------------------------------------------- nodes

            void AddNode(NodeKind kind, double x, double z, int variant = -1)
            {
                var def = NodeTable.Get(kind);
                float fx = (float)x, fz = (float)z, scale = (float)(0.88 + 0.26 * rng.Next01d());
                Nodes.Add(new NodePlacement
                {
                    Kind = kind, Variant = (byte)(variant >= 0 ? variant : rng.Range(0, def.Models.Length)), Position = new Vector3(fx, Height(fx, fz), fz),
                    Yaw = rng.Range(0f, 6.2831853f), Scale = scale, GroundNormal = Normal(fx, fz),
                });
                Occupy(x, z, def.Radius * scale + 0.25, (int)kind);
            }

            int Scatter(NodeKind kind, int count, double cx, double cz, double rx, double rz, double gap, Func<Spot, bool> ok, int variant = -1)
            {
                int placed = 0; double r = NodeTable.Get(kind).Radius + 0.45;
                for (int tries = count * 60; tries > 0 && placed < count; tries--)
                {
                    Dart(cx, cz, rx, rz, out var s);
                    if (!ok(s) || InCamp(s.X, s.Z) || !Free(s.X, s.Z, r, (int)kind, gap)) continue;
                    AddNode(kind, s.X, s.Z, variant); placed++;
                }
                return placed;
            }

            static bool Soil(Spot s) => s.H > 1.3 && s.Slope < 0.7 && s.M.Stream < 0.1 && s.M.Rock < 0.3;
            static bool BeachBack(Spot s) => s.H > 1.0 && s.H < 4.2 && s.Slope < 0.6 && s.M.Stream < 0.1 && s.M.Rock < 0.3;
            static bool Waterline(Spot s) => s.H > 0.12 && s.H < 1.3 && s.Slope < 0.4 && s.M.Rock < 0.3;
            static bool RockFoot(Spot s) => s.H > 1.5 && s.Slope < 0.75 && s.M.Stream < 0.1;
            static bool Wadeable(Spot s) => s.H > -0.75 && s.H < 2.2 && s.Slope < 0.6;

            void BuildNodes()
            {
                // First steps: everything for a first axe and rope lies in sight of where you wash ashore.
                AddNode(NodeKind.DriftwoodPile, 11.5, -90.5); AddNode(NodeKind.DriftwoodPile, -14, -91); AddNode(NodeKind.StonePile, 13.5, -81); AddNode(NodeKind.StonePile, -15.5, -83.5);
                AddNode(NodeKind.FiberBush, -15.5, -72.5); AddNode(NodeKind.FiberBush, 13.5, -72); AddNode(NodeKind.FiberBush, 7.5, -69.5); AddNode(NodeKind.GrapeBush, -9.5, -69.5); AddNode(NodeKind.GrapeBush, 18.5, -76.5);

                // Palms. Groves are 3-5 m trunk to trunk, about one good leap; the gap behind the camp frames the peak.
                Scatter(NodeKind.PalmTree, 4, -27, -85, 9, 5, 3.6, BeachBack, 1); Scatter(NodeKind.PalmTree, 4, 27, -87, 9, 5, 3.6, BeachBack, 1);
                Scatter(NodeKind.PalmTree, 5, -19, -66, 9, 5, 3.2, Soil); Scatter(NodeKind.PalmTree, 5, 21, -65, 9, 5, 3.2, Soil);
                Scatter(NodeKind.PalmTree, 9, -22, -48, 13, 11, 3.3, Soil); Scatter(NodeKind.PalmTree, 8, 9, -33, 14, 10, 3.3, Soil); Scatter(NodeKind.PalmTree, 7, 31, -33, 13, 12, 3.4, Soil);
                Scatter(NodeKind.PalmTree, 8, -15, -3, 12, 14, 3.3, Soil); Scatter(NodeKind.PalmTree, 6, 25, 2, 13, 11, 3.6, Soil); Scatter(NodeKind.PalmTree, 5, -45, -18, 11, 15, 4.0, Soil);
                Scatter(NodeKind.PalmTree, 4, 58, -96, 11, 8, 4.0, BeachBack, 1); Scatter(NodeKind.PalmTree, 4, -60, -96, 10, 9, 4.0, BeachBack, 1);
                Scatter(NodeKind.PalmTree, 3, -42, 36, 10, 9, 4.0, Soil); Scatter(NodeKind.PalmTree, 2, 64, 8, 14, 34, 9, Soil, 2);

                Scatter(NodeKind.YoungPalm, 6, 0, -65, 32, 6, 3.0, Soil); Scatter(NodeKind.YoungPalm, 9, -20, -36, 24, 24, 2.6, Soil); Scatter(NodeKind.YoungPalm, 9, 22, -22, 24, 26, 2.6, Soil);
                Scatter(NodeKind.YoungPalm, 5, -32, 14, 18, 20, 3.0, Soil); Scatter(NodeKind.YoungPalm, 6, 56, -30, 16, 44, 4.0, Soil);

                Scatter(NodeKind.FiberBush, 9, 0, -64, 36, 7, 2.6, Soil); Scatter(NodeKind.FiberBush, 9, -24, -36, 18, 26, 2.4, Soil); Scatter(NodeKind.FiberBush, 8, 22, -28, 22, 20, 2.4, Soil);
                Scatter(NodeKind.FiberBush, 6, -26, 8, 20, 20, 2.6, Soil); Scatter(NodeKind.FiberBush, 5, 56, -8, 14, 40, 5, Soil);

                Scatter(NodeKind.GrapeBush, 6, 0, -72, 42, 9, 4, BeachBack); Scatter(NodeKind.GrapeBush, 4, 56, -94, 13, 12, 4, BeachBack); Scatter(NodeKind.GrapeBush, 4, -58, -88, 13, 16, 4, BeachBack);
                Scatter(NodeKind.GrapeBush, 4, -62, -18, 9, 40, 5, BeachBack); Scatter(NodeKind.GrapeBush, 3, -50, 46, 12, 12, 4, BeachBack);

                Scatter(NodeKind.Boulder, 9, 6, 28, 40, 22, 5, RockFoot); Scatter(NodeKind.Boulder, 6, 62, 16, 18, 46, 6, RockFoot); Scatter(NodeKind.Boulder, 5, 10, 88, 44, 12, 5, RockFoot);
                Scatter(NodeKind.Boulder, 3, 34, -58, 18, 10, 6, RockFoot); Scatter(NodeKind.Boulder, 3, -34, -26, 20, 20, 7, RockFoot);

                Scatter(NodeKind.StonePile, 5, 0, -84, 40, 12, 5, s => s.H > 0.5 && s.H < 3.2 && s.Slope < 0.4); Scatter(NodeKind.StonePile, 6, -24, -36, 14, 44, 5, s => s.M.Stream > 0.35 && s.H > 0.3);
                Scatter(NodeKind.StonePile, 6, 4, 30, 38, 26, 5, RockFoot); Scatter(NodeKind.StonePile, 3, 64, -6, 14, 44, 8, RockFoot); Scatter(NodeKind.StonePile, 2, -52, 50, 10, 10, 6, Waterline);

                Scatter(NodeKind.DriftwoodPile, 3, 0, -93, 46, 9, 9, Waterline); Scatter(NodeKind.DriftwoodPile, 7, -86, -10, 18, 48, 8, Waterline); Scatter(NodeKind.DriftwoodPile, 3, -50, 52, 14, 14, 6, Waterline);
                Scatter(NodeKind.DriftwoodPile, 2, 62, -108, 16, 10, 8, Waterline); Scatter(NodeKind.DriftwoodPile, 2, 5, -134, 56, 12, 14, Waterline); Scatter(NodeKind.DriftwoodPile, 2, -166, -296, 26, 24, 12, Waterline);
                Scatter(NodeKind.DriftwoodPile, 1, 241, -131, 16, 12, 8, Waterline);

                // Glass: a few veins round the crater floor, a couple on the flanks, the rest out at the Stacks.
                Scatter(NodeKind.ObsidianVein, 4, PeakX, PeakZ, 7.4, 7.4, 4.2, s => { double dx = s.X - PeakX, dz = s.Z - PeakZ; return dx * dx + dz * dz > 5.4 * 5.4 && s.Slope < 1.4 && dz > -5; });
                for (int i = 0; i < pedestals.Length && Nodes.Count < 1000; i += PedestalFields)
                {
                    double px = StacksX + pedestals[i], pz = StacksZ + pedestals[i + 1];
                    Occupy(px - pedestals[i + 2] * 0.12, pz + pedestals[i + 2] * 0.10, 2.0, 500); // the needle stands here
                    if (i / PedestalFields != 4) Scatter(NodeKind.ObsidianVein, 1, px, pz, pedestals[i + 2] * 0.62, pedestals[i + 2] * 0.62, 2, s => s.H > 1.0 && s.Slope < 0.6);
                }

                // Scrap: one heap in the lagoon as a promise, the rest where the ship went down.
                Scatter(NodeKind.ScrapHeap, 1, 40, -128, 14, 10, 5, s => s.H > -0.5 && s.H < 1.2 && s.Slope < 0.5);
                Scatter(NodeKind.ScrapHeap, 8, 240.6, -131.6, 17, 13, 4.2, Wadeable); Scatter(NodeKind.ScrapHeap, 3, 252, -126, 22, 18, 4.2, Wadeable);
                Scatter(NodeKind.BonePile, 8, BoneX + 2, BoneZ + 2, 23, 23, 5, s => s.H > 0.1 && s.Slope < 0.6); Scatter(NodeKind.BonePile, 1, -84, -30, 12, 14, 5, Waterline); Scatter(NodeKind.BonePile, 1, -52, 54, 9, 9, 5, Waterline);
            }

            // ---------------------------------------------------------------- scenery

            static Quaternion Yaw(double radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)radians);

            /// <summary>Shortest turn that takes straight up to n, partway.</summary>
            static Quaternion Lean(Vector3 n, float share)
            {
                n = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, n, share));
                return Quaternion.Normalize(new Quaternion(Vector3.Cross(Vector3.UnitY, n), 1 + n.Y));
            }

            void Prop(string model, double x, double y, double z, Quaternion rot, double scale, PropCollider collider, float draw) => Props.Add(new PropPlacement
            { Model = model, Position = new Vector3((float)x, (float)y, (float)z), Rotation = rot, Scale = new Vector3((float)scale), Collider = collider, DrawDistance = draw });

            /// <summary>On the ground, leaning partly with the slope.</summary>
            void Ground(string model, double x, double z, double yaw, double scale, PropCollider collider, float draw, float lean = 0.5f, double sink = 0)
            {
                float fx = (float)x, fz = (float)z;
                Prop(model, x, Height(fx, fz) - sink, z, Lean(Normal(fx, fz), lean) * Yaw(yaw), scale, collider, draw);
            }

            double Turn => rng.Next01d() * 6.283185307;
            double Between(double a, double b) => a + (b - a) * rng.Next01d();

            int Strew(string[] models, int count, double cx, double cz, double rx, double rz, double radius, double gap, int kind, double minScale, double maxScale, float draw, Func<Spot, bool> ok, float lean = 0.5f, PropCollider collider = PropCollider.None, double sink = 0)
            {
                int placed = 0;
                for (int tries = count * 50; tries > 0 && placed < count; tries--)
                {
                    Dart(cx, cz, rx, rz, out var s);
                    if (!ok(s) || InCamp(s.X, s.Z) || !Free(s.X, s.Z, radius, kind, gap)) continue;
                    double scale = Between(minScale, maxScale);
                    Ground(models[rng.Range(0, models.Length)], s.X, s.Z, Turn, scale, collider, draw, lean, sink);
                    Occupy(s.X, s.Z, radius * scale, kind); placed++;
                }
                return placed;
            }

            static readonly string[] fern = { "fern_a", "fern_b" }, leafy = { "broadleaf_a" }, grass = { "grass_clump_a", "grass_clump_b" }, creeper = { "beach_creeper" }, corals = { "coral_a", "coral_b", "coral_c" },
                kelp = { "kelp_a" }, seagrass = { "seagrass_a" }, shells = { "shells_a" }, stars = { "starfish" }, log = { "driftwood_log" }, flat = { "rock_flat" }, vine = { "vine_a" }, cliffs = { "cliff_a", "cliff_b", "cliff_c" },
                scrub = { "bush_grape_bare" }, thicket = { "bush_grape_bare", "broadleaf_a", "bush_grape_bare" }, skirt = { "fern_a", "grass_clump_a", "fern_b", "fern_a" }, foot = { "fern_a", "grass_clump_b", "grass_clump_a" };

            const int KFern = 100, KLeaf = 101, KGrass = 102, KShore = 103, KCoral = 104, KKelp = 105, KSea = 106, KLog = 107, KRock = 108, KVine = 109, KScrub = 110;

            void BuildCamp()
            {
                // The Marigold's mast, planted in the sand with the session board nailed on, square to whoever just washed up.
                Ground("camp_mast", 3.2, -83.2, Math.Atan2(0 - 3.2, -88.9 + 83.2), 1, PropCollider.Mesh, 400, 0);
                Ground("camp_shelter", -10, -76.5, Math.Atan2(6.5, -3.0), 1, PropCollider.Mesh, 200, 0.4f);
                Ground("camp_crate", -13.2, -79.6, 0.5, 1, PropCollider.Box, 90); Ground("camp_crate", -12.3, -80.8, 1.9, 0.9, PropCollider.Box, 90); Ground("camp_crate", 6.6, -81.4, 2.6, 1, PropCollider.Box, 90);
                Ground("camp_barrel", -7.2, -74.4, 0.2, 1, PropCollider.Box, 90); Ground("camp_barrel", 7.6, -82.5, 1.1, 1, PropCollider.Box, 90); Ground("camp_barrel", 5.9, -80.2, 4.1, 0.95, PropCollider.Box, 90);
                // One torch to each side of the board (they burn at night, see CampTorches), one by the fire.
                Ground("camp_torch", 4.8, -84.7, 0, 1, PropCollider.Capsule, 120, 0); Ground("camp_torch", 1.1, -82.6, 1, 1, PropCollider.Capsule, 120, 0); Ground("camp_torch", -0.6, -76.4, 2, 1, PropCollider.Capsule, 120, 0);
                // Driftwood benches round the cold fire.
                Ground("driftwood_log", -5.9, -81.3, 0.75, 0.75, PropCollider.Mesh, 120); Ground("driftwood_log", -2.4, -76.9, 1.75, 0.8, PropCollider.Mesh, 120); Ground("driftwood_log", -0.9, -80.3, 3.0, 0.7, PropCollider.Mesh, 120);
            }

            void BuildLandmarks()
            {
                // The bow lies with its broken end open to the cay; the stern slid down the reef.
                Prop("wreck_bow", 259.5, -2.9, -120.5, Yaw(1.075) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.15f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.24f), 1, PropCollider.Mesh, 900);
                Prop("wreck_stern", 224, -4.6, -153.5, Yaw(3.72) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.10f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.38f), 1, PropCollider.Mesh, 900);
                Prop("leviathan_skeleton", BoneX + 0.5, -0.45, BoneZ + 0.5, Yaw(Math.Atan2(0.77, 0.64)), 1, PropCollider.Mesh, 900);
                Occupy(259.5, -120.5, 7, 600); Occupy(224, -153.5, 9, 600); Occupy(BoneX + 11, BoneZ + 9, 4, 600);

                for (int i = 0; i < pedestals.Length; i += PedestalFields)
                {
                    double r = pedestals[i + 2], x = StacksX + pedestals[i] - r * 0.12, z = StacksZ + pedestals[i + 1] + r * 0.10;
                    Ground("rock_stack", x, z, Turn, 0.62 + 0.075 * r, PropCollider.Mesh, 900, 0.12f, 0.5);
                }
                // A few drowned needles off the edge, and lone ones around the island to steer by.
                Prop("rock_stack", StacksX + 30, -7, StacksZ + 10, Yaw(1), 0.85, PropCollider.Mesh, 900); Prop("rock_stack", StacksX - 12, -8, StacksZ + 34, Yaw(4), 1.0, PropCollider.Mesh, 900);
                Ground("rock_stack", 106, 24, 0.7, 1.35, PropCollider.Mesh, 900, 0, 0.6); Ground("rock_stack", 110, 17, 2.7, 1.0, PropCollider.Mesh, 900, 0, 0.6); Ground("rock_stack", -20, 124, 2.2, 1.1, PropCollider.Mesh, 900, 0, 0.6);
                Ground("rock_arch", 103, 51, 0.5, 1.55, PropCollider.Mesh, 900, 0, 0.8); Ground("rock_arch", 46, 104, 2.1, 0.9, PropCollider.Mesh, 700, 0, 0.5);
            }

            /// <summary>Walks the eastern coastline and hangs cliff faces on it, outward side seaward, with a broken upper tier.</summary>
            void BuildCliffs()
            {
                for (int i = 0; i < 27; i++)
                {
                    // Bearings by a quadratic so the modules crowd towards the ends where the cliff turns.
                    double bearing = -0.60 + i * 0.0655, cx = Math.Cos(bearing), cz = Math.Sin(bearing);
                    double lo = 62, hi = 128;
                    for (int k = 0; k < 24; k++) { double mid = (lo + hi) / 2; if (Evaluate(cx * mid, cz * mid, out _) > 0.4) lo = mid; else hi = mid; }
                    double x = cx * lo, z = cz * lo;
                    double top = Evaluate(x - cx * 7, z - cz * 7, out _);
                    if (top < 4.5) continue;
                    double gx = Evaluate(x + 2, z, out _) - Evaluate(x - 2, z, out _), gz = Evaluate(x, z + 2, out _) - Evaluate(x, z - 2, out _);
                    double yaw = Math.Atan2(-gx, -gz) + Between(-0.16, 0.16), scale = Between(0.95, 1.25);
                    // From the land side a module is a black block with a flat top: none may stand higher than the ground it holds up.
                    string model = cliffs[(i * 7 + (i >> 2)) % 3], upper = cliffs[(i * 5 + 1) % 3];
                    double Tall(string m) => m == "cliff_a" ? 9.4 : m == "cliff_b" ? 10.2 : 8.1;
                    Prop(model, x - cx * 0.6, Math.Min(-1.6 + Between(-0.5, 0.3), top + 0.3 - Tall(model) * scale), z - cz * 0.6, Yaw(yaw), scale, PropCollider.Mesh, 450);
                    if (top > 9 && i % 3 != 1) Prop(upper, x - cx * 3.6, Math.Min(top - 6.6 + Between(-0.6, 0.2), top + 0.4 - Tall(upper) * scale * 0.72), z - cz * 3.6, Yaw(yaw + Between(-0.35, 0.35)), scale * 0.72, PropCollider.Mesh, 450);
                    // Low shelves at the foot: the only way out for whoever falls off.
                    if (i % 4 == 2) { double sx = x + cx * 3.2, sz = z + cz * 3.2; Prop("rock_flat", sx, 0.05, sz, Yaw(Turn), Between(1.3, 1.8), PropCollider.Mesh, 300); }
                    if (top > 8 && i % 2 == 0) Prop("vine_a", x - cx * 4.5, top - 0.2, z - cz * 4.5, Yaw(yaw), Between(0.9, 1.4), PropCollider.None, 80);
                }
            }

            void BuildGreenery()
            {
                for (int i = 0; i < hollows.Length; i += 4)
                {
                    double x = hollows[i], z = hollows[i + 1], r = hollows[i + 2];
                    Strew(leafy, 4, x, z, r * 1.05, r * 1.05, 0.8, 2.6, KLeaf, 0.85, 1.35, 75, Soil, 0.3f);
                    Strew(fern, 15, x, z, r * 0.9, r * 0.9, 0.42, 1.15, KFern, 0.7, 1.35, 42, s => s.Slope < 0.9 && s.M.Stream < 0.2 && s.M.Rock < 0.4);
                }
                Strew(fern, 30, -20, -26, 16, 54, 0.42, 1.3, KFern, 0.6, 1.2, 42, s => s.H > 1.6 && s.Slope < 1.0 && s.M.Stream < 0.05 && s.M.Jungle > 0.5 && Evaluate(s.X + 3, s.Z, out var e) > -99 && (e.Stream > 0.1 || Evaluate(s.X - 3, s.Z, out e) > -99 && e.Stream > 0.1));
                Strew(fern, 26, 12, -18, 46, 44, 0.42, 2.2, KFern, 0.6, 1.2, 42, s => Soil(s) && s.M.Jungle > 0.6);
                Strew(leafy, 16, 2, -26, 44, 42, 0.8, 5, KLeaf, 0.8, 1.4, 75, s => Soil(s) && s.M.Jungle > 0.6, 0.3f);
                Strew(vine, 10, -4, -14, 44, 44, 0.5, 6, KVine, 0.8, 1.2, 60, s => s.Slope > 0.85 && s.M.Rock < 0.3 && s.H > 3, 0.2f);
                Strew(grass, 34, 0, -67, 62, 13, 0.3, 1.5, KGrass, 0.7, 1.25, 36, s => BeachBack(s) && s.H > 1.8);
                Strew(grass, 28, 64, 2, 18, 52, 0.3, 2.2, KGrass, 0.8, 1.4, 36, s => Soil(s) && s.H > 6);
                Strew(grass, 10, -56, 10, 10, 50, 0.3, 2.2, KGrass, 0.7, 1.1, 36, BeachBack);
                Strew(creeper, 16, 0, -76, 66, 14, 0.7, 4, KShore, 0.8, 1.3, 45, s => s.H > 1.3 && s.H < 2.7 && s.Slope < 0.3, 1);
            }

            static bool Green(SurfaceKind k) => k == SurfaceKind.Grass || k == SurfaceKind.JungleSoil;
            static bool Land(SurfaceKind k) => Green(k) || k == SurfaceKind.Sand || k == SurfaceKind.Rock;

            void Grow(string[] models, double x, double z, double radius, double gap, int kind, double scale, float draw)
            {
                var s = Look(x, z);
                if (s.H < 1.5 || s.Slope > 1.05 || s.M.Stream > 0.15 || InCamp(x, z) || !Free(x, z, radius * scale, kind, gap)) return;
                Ground(models[rng.Range(0, models.Length)], x, z, Turn, scale, PropCollider.None, draw, 0.35f, 0.03);
                Occupy(x, z, radius * scale * 0.8, kind);
            }

            /// <summary>
            /// Growth along the seams of the hill: wherever grass, bare soil, sand and rock meet, something grows over the line, in thickets
            /// with gaps between them, and a few bushes stand about on the open green. Comes last and draws its own numbers, so nothing
            /// placed before it moves. Scenery only: these cannot be gathered, so none of them look like the ones that can.
            /// </summary>
            void BuildUndergrowth()
            {
                rng = new Rng(640917);
                const double step = 4; const int n = 54, half = n / 2;
                var ground = new SurfaceKind[n * n];
                for (int i = 0; i < ground.Length; i++) ground[i] = Surface((float)((i % n - half) * step), (float)((i / n - half) * step));
                for (int i = 0; i < ground.Length - n; i++)
                    for (int side = 0; side < 2 && i % n < n - 1; side++)
                    {
                        SurfaceKind a = ground[i], b = ground[side == 0 ? i + 1 : i + n];
                        if (a == b || !Land(a) || !Land(b) || !Green(a) && !Green(b)) continue;
                        double x = (i % n - half + (side == 0 ? 0.5 : 0)) * step, z = (i / n - half + (side == 1 ? 0.5 : 0)) * step;
                        double thick = Noise.Gradient(x / 13, z / 13, 131) + (z < 0 ? 0.10 : -0.06); // denser on the side that looks at the camp
                        if (thick < -0.10) continue;
                        bool sandy = a == SurfaceKind.Sand || b == SurfaceKind.Sand, stony = a == SurfaceKind.Rock || b == SurfaceKind.Rock;
                        if (!stony && thick > 0.04) Grow(sandy ? scrub : thicket, x + Between(-1, 1), z + Between(-1, 1), 0.7, 2.6, KScrub, Between(1.0, 1.75), 95);
                        for (int k = thick > 0.2 && !stony ? 2 : 1; k > 0; k--)
                            Grow(sandy ? grass : stony ? foot : skirt, x + Between(-2.1, 2.1), z + Between(-2.1, 2.1), 0.35, 1.5, KFern, Between(0.95, 1.6), stony ? 50 : 65);
                    }
                // The bare slopes under the palms that face the camp, then loners on the open green.
                Func<Spot, bool> slope = s => Soil(s) && Surface((float)s.X, (float)s.Z) == SurfaceKind.JungleSoil;
                Strew(thicket, 34, 14, -52, 66, 22, 0.75, 4.2, KScrub, 0.9, 1.6, 95, slope, 0.3f, PropCollider.None, 0.03);
                Strew(skirt, 52, 14, -50, 66, 24, 0.4, 2.2, KFern, 0.9, 1.5, 65, slope);
                Func<Spot, bool> meadow = s => Soil(s) && Surface((float)s.X, (float)s.Z) == SurfaceKind.Grass;
                Strew(scrub, 26, 40, -14, 50, 62, 0.75, 6, KScrub, 0.9, 1.6, 95, meadow, 0.3f, PropCollider.None, 0.03);
                Strew(grass, 30, 40, -14, 50, 62, 0.35, 3.5, KGrass, 1.0, 1.6, 50, meadow);
            }

            void BuildShore()
            {
                Strew(log, 5, 0, -92, 52, 12, 1.3, 9, KLog, 0.8, 1.15, 160, Waterline, 1, PropCollider.Mesh); Strew(log, 5, -84, -4, 20, 46, 1.3, 10, KLog, 0.8, 1.2, 160, Waterline, 1, PropCollider.Mesh);
                Strew(log, 2, -50, 54, 14, 12, 1.3, 8, KLog, 0.8, 1.1, 160, Waterline, 1, PropCollider.Mesh);
                Strew(shells, 12, 0, -94, 56, 14, 0.25, 4, KShore, 0.8, 1.2, 20, Waterline, 1); Strew(shells, 5, -90, -6, 18, 42, 0.25, 4, KShore, 0.8, 1.3, 20, Waterline, 1);
                Strew(stars, 7, -86, -6, 18, 40, 0.2, 3, KShore, 0.8, 1.3, 20, s => s.H > -0.6 && s.H < 0.1, 1); Strew(stars, 6, 0, -112, 44, 16, 0.2, 5, KShore, 0.8, 1.2, 20, s => s.H > -1.1 && s.H < -0.2, 1);
                Strew(flat, 9, 14, 100, 60, 18, 1.2, 6, KRock, 0.9, 1.7, 250, s => s.H > -1.6 && s.H < 1.8, 0.6f, PropCollider.Mesh, 0.1); Strew(flat, 5, -90, -8, 20, 42, 1.0, 9, KRock, 0.7, 1.2, 200, s => s.H > -0.4 && s.H < 0.6, 0.8f, PropCollider.Mesh, 0.1);
                Strew(flat, 6, 4, 26, 40, 20, 1.2, 8, KRock, 0.8, 1.4, 200, s => s.M.Rock > 0.4 && s.Slope < 0.9, 0.9f, PropCollider.Mesh, 0.1);
            }

            void BuildSea()
            {
                Func<Spot, bool> reef = s => s.M.Reef > 0.55 && s.H < -1.2 && s.H > -8;
                Strew(corals, 20, 20, -146, 80, 30, 0.6, 2.2, KCoral, 0.7, 1.5, 48, reef); Strew(corals, 12, 118, -20, 26, 80, 0.6, 2.4, KCoral, 0.8, 1.6, 48, reef); Strew(corals, 12, -124, 0, 26, 80, 0.6, 2.4, KCoral, 0.8, 1.5, 48, reef);
                Strew(corals, 14, WreckX, WreckZ, 46, 36, 0.6, 2.2, KCoral, 0.7, 1.6, 48, reef); Strew(corals, 10, BoneX, BoneZ, 40, 40, 0.6, 2.2, KCoral, 0.7, 1.5, 48, reef);
                Func<Spot, bool> deepShelf = s => s.H < -5.2 && s.H > -10 && s.M.Reef < 0.3 && s.Slope < 0.8;
                Strew(kelp, 9, 108, 0, 12, 34, 0.6, 1.8, KKelp, 0.75, 1.15, 70, deepShelf, 0.1f); Strew(kelp, 9, 60, 116, 34, 14, 0.6, 1.8, KKelp, 0.75, 1.15, 70, deepShelf, 0.1f); Strew(kelp, 8, -40, -146, 30, 12, 0.6, 1.8, KKelp, 0.7, 1.0, 70, s => s.H < -4.6 && s.H > -10 && s.M.Reef < 0.3, 0.1f);
                Strew(kelp, 8, StacksX, StacksZ, 34, 34, 0.6, 2.0, KKelp, 0.9, 1.3, 70, s => s.H < -6 && s.H > -12, 0.1f);
                Func<Spot, bool> meadow = s => s.H < -0.55 && s.H > -4 && s.M.Reef < 0.25 && s.Slope < 0.4;
                Strew(seagrass, 16, -8, -114, 40, 13, 0.5, 1.6, KSea, 0.7, 1.2, 38, meadow); Strew(seagrass, 12, -112, 24, 16, 34, 0.5, 1.8, KSea, 0.7, 1.3, 38, meadow); Strew(seagrass, 8, -66, 70, 16, 16, 0.5, 1.8, KSea, 0.7, 1.2, 38, meadow);
            }

            public void Build()
            {
                BuildNodes();
                BuildCamp(); BuildLandmarks(); BuildCliffs(); BuildGreenery(); BuildShore(); BuildSea();
                BuildUndergrowth();
            }
        }
    }
}
