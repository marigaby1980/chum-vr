using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace ShotDump
{
    /// <summary>Everything that moves: rafts, structures, items, creatures, ropes, water effects, gore, boards.</summary>
    public sealed partial class Stage
    {
        public readonly FxSim Fx;
        public readonly VisorSim Visor = new VisorSim();
        public bool NoVisor;    // seen by somebody else
        bool EyeUnder => Eye.Y < OceanWaves.Height(Eye.X, Eye.Z, Now, World.Storm01);
        readonly SeaFoam foam = new SeaFoam();
        Vector3 OnBody(MonsterState m, Vector3 bind) => AnimatorOf(m) != null ? Skinning.Carry(AnimatorOf(m), bind) : m.Position;
        readonly Dictionary<int, IMonsterAnimator> monsters = new Dictionary<int, IMonsterAnimator>();
        readonly Dictionary<int, IApeAnimator> apes = new Dictionary<int, IApeAnimator>();
        public byte Self;                                           // whose eyes these are; 0 = a camera
        public byte Inside;                                         // whose head the camera is still in, on its way out
        public bool Dropping;                                       // draw rain
        readonly Dictionary<int, int> flames = new Dictionary<int, int>();
        int nextId = 1;
        public int NewId() => nextId++;
        public int LastId => nextId - 1;

        // ------------------------------------------------------------------ setting a scene
        public RaftState Raft(Vector3 at, float yaw, CellKind kind, params (int x, int z)[] cells)
        {
            var r = new RaftState { Id = NewId(), Position = at, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) };
            foreach (var (x, z) in cells) r.Cells[new CellCoord(x, z)] = new RaftCell { Kind = kind, Health01 = 1 };
            World.Rafts[r.Id] = r; return r;
        }

        /// <summary>Lays a raft on the waves the way buoyancy would, as high as the game lets it float with this crew and these buildings.</summary>
        public void Float(RaftState r, float yaw)
        {
            float load = RaftBuilding.StructureMass(World, r.Id); foreach (var p in World.Players.Values) if (p.Pose.FrameRaft == r.Id) load += RaftBuilding.ApeMass + 10; float freeboard = RaftBuilding.Freeboard(load / MathF.Max(1, RaftBuilding.Capacity(r)));
            float h = Tuning.CellSize / 2, y = 0; Vector3 side = Vector3.Zero, ahead = Vector3.Zero; int n = 0;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            foreach (var c in r.Cells.Keys)
                for (int i = 0; i < 4; i++)
                {
                    var l = c.LocalCentre + new Vector3((i & 1) * 2 - 1, 0, (i >> 1) * 2 - 1) * h; var w = r.Position + Vector3.Transform(l, q);
                    float height = OceanWaves.Height(w.X, w.Z, World.Time, World.Storm01); y += height; side += new Vector3(l.X * height, l.X * l.X, l.X); ahead += new Vector3(l.Z * height, l.Z * l.Z, l.Z); n++;
                }
            y /= n; float cx = side.Z / n, cz = ahead.Z / n, sx = (side.X / n - cx * y) / MathF.Max(0.01f, side.Y / n - cx * cx), sz = (ahead.X / n - cz * y) / MathF.Max(0.01f, ahead.Y / n - cz * cz);
            var up = Vector3.Normalize(new Vector3(-sx * 0.85f, 1, -sz * 0.85f)); var tilt = Quaternion.Normalize(new Quaternion(Vector3.Cross(Vector3.UnitY, up), 1 + up.Y));
            r.Rotation = q * tilt; r.Position = new Vector3(r.Position.X, y + freeboard - sx * cx * 0.85f - sz * cz * 0.85f, r.Position.Z);
        }

        public StructureState Build(StructureKind kind, RaftState raft, Vector3 at, float yaw, bool active = false, float a = 0, float b = 0)
        {
            var s = new StructureState { Id = NewId(), Kind = kind, RaftId = raft?.Id ?? 0, Position = at, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), Active = active, ValueA = a, ValueB = b };
            World.Structures[s.Id] = s; return s;
        }

        public WorldItemState Item(ItemId id, Vector3 at, Quaternion rotation, RaftState raft = null, int count = 1)
        {
            var i = new WorldItemState { Id = NewId(), Stack = new ItemStack(id, count), Position = at, Rotation = rotation, Frame = raft != null ? AnchorKind.Raft : AnchorKind.World, FrameId = raft?.Id ?? 0 };
            World.Items[i.Id] = i; return i;
        }

        /// <summary>An ape standing on its feet and knuckles. feet in the raft's space when it is aboard one.</summary>
        public PlayerState Ape(int id, string name, uint fur, Vector3 feet, float yaw, float pitch = 0, float eyes = 0.56f)
        {
            var p = new PlayerState { Id = (byte)id, Name = name, FurColor = fur }; World.Players[p.Id] = p;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw); var f = Vector3.Transform(Vector3.UnitZ, turn); var s = Vector3.Transform(Vector3.UnitX, turn);
            p.Pose.Head = feet + Vector3.UnitY * eyes; p.Pose.HeadRot = turn * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
            p.Pose.HandL = feet + f * 0.24f - s * 0.27f + Vector3.UnitY * 0.035f; p.Pose.HandR = feet + f * 0.20f + s * 0.27f + Vector3.UnitY * 0.035f;
            p.Pose.HandLRot = p.Pose.HandRRot = turn; p.Pose.Flags = PoseFlags.TouchLeft | PoseFlags.TouchRight;
            return p;
        }

        /// <summary>Fingers and back of the hand along these directions.</summary>
        public static Quaternion Palm(Vector3 fingers, Vector3 back) => LookRotation(fingers, back);

        /// <summary>A fist round a handle: item +Y along up, fingers wrapping towards fingers.</summary>
        public static Quaternion Fist(bool left, Vector3 up, Vector3 fingers)
        {
            up = Vector3.Normalize(up); fingers = Vector3.Normalize(fingers - up * Vector3.Dot(up, fingers)); var x = left ? up : -up;
            return LookRotation(fingers, Vector3.Cross(fingers, x));
        }

        public MonsterState Monster(MonsterKind kind, Vector3 at, Quaternion facing, float scale, MonsterAction action)
        {
            var m = new MonsterState { Id = NewId(), Kind = kind, Position = at, Rotation = facing, Scale = scale, Action = action, ActionStart = Now - 2 };
            World.Monsters[m.Id] = m; return m;
        }

        // ------------------------------------------------------------------ running it
        /// <summary>Plays the last few seconds before the picture, so that bodies, trails and drops have a past. t runs up to 0.</summary>
        public void Run(float seconds, Action<float> script = null, float dt = 1 / 60f)
        {
            int n = (int)MathF.Round(seconds / dt);
            for (int i = 1; i <= n; i++)
            {
                World.Time = Now - (n - i) * (double)dt; script?.Invoke((float)(World.Time - Now));
                Animate(dt);
                Fx.Shed(World, World.Time, dt, OnBody);
                Fx.Torches(CampTorches.Lit(World.Hour) > 0.1f);
                Fx.Step(dt, World.Time, World.Storm01, World.WindHeading, World.WindSpeed);
                StepGore(dt); Visor.Under(EyeUnder); Visor.Step(dt);
            }
        }

        IMonsterAnimator AnimatorOf(MonsterState m)
        {
            if (!monsters.TryGetValue(m.Id, out var a)) { var model = Model(MonsterTable.Get(m.Kind).Model); monsters[m.Id] = a = NewMonster(m.Kind, model?.Skeleton); }
            return a;
        }

        IApeAnimator AnimatorOf(PlayerState p) { if (!apes.TryGetValue(p.Id, out var a)) apes[p.Id] = a = NewApe(Model("ape")?.Skeleton); return a; }

        /// <summary>Somebody who looks at their own body from outside, as in Views.Beasts.</summary>
        public (bool On, Vector3 Eye, Vector3 Body) Watches;

        void Animate(float dt)
        {
            foreach (var m in World.Monsters.Values) { var a = AnimatorOf(m); a?.Update(m, World, World.Time, dt); if (a is MonsterAnimator b) b.StepAside(Watches.Eye, Watches.Body, Watches.On, dt); }
            foreach (var p in World.Players.Values) AnimatorOf(p)?.Update(p, World, World.Time, dt, p.Id == Self);
        }

#if CREATURES
        static IMonsterAnimator NewMonster(MonsterKind k, SkeletonDef s) => CreatureAnimators.Monster(k, s);
        static IApeAnimator NewApe(SkeletonDef s) => CreatureAnimators.Ape(s);
#else
        static IMonsterAnimator NewMonster(MonsterKind k, SkeletonDef s) => null;
        static IApeAnimator NewApe(SkeletonDef s) => null;
#endif

        public Vector3 PartOf(MonsterState m, MonsterPart part) => AnimatorOf(m)?.PartPosition(part) ?? m.Position;

        // ------------------------------------------------------------------ drawing it
        static readonly Quaternion upright = Quaternion.Identity;
        static Matrix4x4 Place(Vector3 at, Quaternion q, float scale = 1) => Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(at);

        void Populate()
        {
            Rafts(); Structures(); Items(); Creatures(); Ropes(); Water(); Gore(); Boards();
        }

        void Rafts()
        {
            foreach (var r in World.Rafts.Values)
            {
                var m = Place(r.Position, r.Rotation);
                foreach (var g in r.Cells.GroupBy(c => (c.Value.Kind, c.Value.Health01 < 0.5f)))
                    Rigid(CellTable.Get(g.Key.Kind).Model + (g.Key.Item2 ? "_damaged" : ""), g.Select(c => Matrix4x4.CreateTranslation(c.Key.LocalCentre) * m).ToList());
            }
        }

        void Structures()
        {
            foreach (var s in World.Structures.Values)
            {
                var at = Place(World.WorldPosition(s), World.WorldRotation(s)); RaftState raft = null; if (s.RaftId != 0) World.Rafts.TryGetValue(s.RaftId, out raft);
                Rigid(StructureTable.Get(s.Kind).Model, at, 0, n => StructureParts.Move(n.Name, s, raft), s.Kind == StructureKind.LanternPost && s.Active ? Awake(1) : null);
            }
        }

        static Dictionary<string, object> Awake(float glow) => new Dictionary<string, object> { ["values"] = new Dictionary<string, object> { ["_Glow"] = new[] { 0f, 0, 0, glow } } };

        /// <summary>A blade that has just been used.</summary>
        static readonly Dictionary<string, object> Bloody = new Dictionary<string, object> { ["values"] = new Dictionary<string, object> { ["_Surface"] = new[] { 0.4f, 1, 0.62f, 0 } } };

        Vector3 PlaceOf(WorldItemState i) => i.Frame == AnchorKind.Monster && World.Monsters.TryGetValue(i.FrameId, out var m) && AnimatorOf(m) != null ? Skinning.Carry(AnimatorOf(m), i.Position) : World.WorldPosition(i);

        void Items()
        {
            foreach (var i in World.Items.Values)
            {
                var def = ItemTable.Get(i.Stack.Id); string model = def?.Model ?? (i.ContainerKind == ContainerKind.ChumBag ? "chum_bag" : i.ContainerKind == ContainerKind.FlotsamBarrel ? "flotsam_barrel" : "flotsam_crate");
                Rigid(model, Place(PlaceOf(i), World.WorldRotation(i)));
            }
            foreach (var p in World.Players.Values)
                for (int h = 0; h < 2; h++)
                {
                    var stack = h == 0 ? p.HeldL : p.HeldR; if (stack.IsEmpty) continue;
#if CREATURES
                    ApeHands.ItemPose(h == 0, h == 0 ? p.Pose.HandL : p.Pose.HandR, h == 0 ? p.Pose.HandLRot : p.Pose.HandRRot, stack.Id, out var at, out var rot);
                    Rigid(ItemTable.Get(stack.Id).Model, Place(at, rot), 0, null, stack.Id == ItemId.Lantern ? Awake(1) : stack.Id == ItemId.GlowGland ? Awake(0.4f) : stack.Id == ItemId.BoneKnife && World.Monsters.Values.Any(m => m.ButcherStage > 0 && Vector3.Distance(m.Position, p.Pose.Head) < 4) ? Bloody : null);
#endif
                }
        }

        readonly Vector4[] wounds = new Vector4[8]; readonly float[] ages = new float[8];
        Dictionary<string, object> LookOf(ICreatureAnimator a, List<WoundMark> marks, uint fur, Vector3 centre)
        {
            Materials.Creature(a.Look, marks, World.Time, out var look, out var look2, wounds, ages);
            var v = new Dictionary<string, object> { ["_Look"] = SceneFile.Four(look), ["_Look2"] = SceneFile.Four(look2), ["_WoundAge0"] = ages.Take(4).ToArray(), ["_WoundAge1"] = ages.Skip(4).ToArray() };
            for (int i = 0; i < 8; i++) v["_Wound" + i] = SceneFile.Four(wounds[i]);
            if (fur != 0) v["_Fur"] = SceneFile.Four(new Vector4(Materials.Linear(fur), 1));
            return new Dictionary<string, object> { ["values"] = v, ["centre"] = new[] { centre.X, centre.Y, centre.Z } };
        }

        void Creatures()
        {
            foreach (var p in World.Players.Values)
            {
                var m = Model("ape"); var a = AnimatorOf(p); if (m == null || a == null || a.RootScale == 0) continue;
                Posed(m, a, LookOf(a, p.Wounds, p.FurColor, p.Pose.Head), p.Id == Self || p.Id == Inside ? n => n.Name.StartsWith("ape_head") : null, p.Pose.Head);
                if (p.LostLimbs != LimbFlags.None && Model(CreatureParts.Stumps) != null) Posed(Model(CreatureParts.Stumps), a, LookOf(a, p.Wounds, p.FurColor, p.Pose.Head), n => !CreatureParts.Shows(n.Name, p.LostLimbs), p.Pose.Head);
                for (int slot = 0; slot < 2; slot++) Worn(slot == 0 ? p.WornBack : p.WornBody, a);
            }
            foreach (var c in World.Monsters.Values)
            {
                var m = Model(MonsterTable.Get(c.Kind).Model); var a = AnimatorOf(c); if (m == null || a == null) continue;
                if (CreatureParts.OnlyRibs(a.Look) && Model(CreatureParts.Ribs(m.Name)) != null) { Rigid(CreatureParts.Ribs(m.Name), Place(a.RootPosition, a.RootRotation, a.RootScale)); continue; }
                if (CreatureParts.IsCarcass(a.Look) && Model(CreatureParts.Carcass(m.Name)) is GlbModel cut) Posed(cut, a, LookOf(a, c.Wounds, 0, c.Position), n => !CreatureParts.ShowsCut(n.Name, CreatureParts.Stage(a.Look)), c.Position);
                else Posed(m, a, LookOf(a, c.Wounds, 0, c.Position), null, c.Position);
#if CREATURES
                if (a is MonsterAnimator ma && ma.GutCount > 1) { var g = Tubes.NewGuts(ma.GutCount); Tubes.Along(g, ma.Guts.AsSpan(0, ma.GutCount), ma.GutRadius, Tubes.GutSides, 0.28f, 0, 1); Out.Draw(Materials.Find("Guts"), Out.Mesh(g), new[] { Matrix4x4.Identity }, 0, g.IndexCount); }
#endif
            }
        }

        void Posed(GlbModel m, ICreatureAnimator a, Dictionary<string, object> extra, Func<GlbNode, bool> skip, Vector3 at)
        {
            var palette = new Matrix4x4[a.Skeleton.Names.Length]; Skinning.Palette(a.Skeleton, a.Pose, palette);
            m.Bounds(out var lo, out var hi); int lod = Vector3.Distance(at, Eye) > (hi - lo).Length() * a.RootScale * (Desktop ? 9 : 5) + 4 ? 1 : 0;
            Skinned(m, palette, Place(a.RootPosition, a.RootRotation, a.RootScale), lod, extra, skip);
        }

        void Worn(ItemId id, ICreatureAnimator a)
        {
            if (id == ItemId.None) return; int chest = a.Skeleton.Find("chest"); if (chest < 0) return;
            string model = "worn_" + ItemTable.Get(id).Model.Replace("item_", ""); if (Model(model) == null) return;
            var b = a.Pose[chest]; var turn = Matrix4x4.CreateFromQuaternion(b.Rotation); turn.Translation = b.Position - Vector3.TransformNormal(a.Skeleton.BindPosition[chest], turn);
            Rigid(model, turn * Place(a.RootPosition, a.RootRotation, a.RootScale));
        }

        public void Rope(Vector3 from, Vector3 to, float rest, float tension = 0, float radius = 0.014f)
        {
            var m = Tubes.NewRope(); Tubes.Rope(m, from, to, rest, tension, World.Time, radius); Out.Draw(Materials.Find("Rope"), Out.Mesh(m), new[] { Matrix4x4.Identity }, 0, m.IndexCount);
        }

        void Ropes()
        {
            foreach (var t in World.Tethers.Values)
            {
                if (!World.Items.TryGetValue(t.ItemEntity, out var head)) continue; Vector3 from;
                if (t.TiedToStructure != 0) from = World.WorldPosition(World.Structures[t.TiedToStructure]) + Vector3.UnitY * 0.5f;
                else { if (!World.Players.TryGetValue(t.Player, out var p)) continue; from = t.Hand == Hand.Left ? p.Pose.HandL : p.Pose.HandR; }
                Rope(from, PlaceOf(head), t.RestLength, t.Tension01);
            }
        }

        void Quads(string material, MeshData m) { if (m.IndexCount > 0) Out.Draw(Materials.Find(material), Out.Mesh(m), new[] { Matrix4x4.Identity }, 0, m.IndexCount); }

        void Water()
        {
            foam.Build(World, Fx, Eye, OnBody); if (Get("foam", 1) > 0) Quads("Foam", foam.Mesh); Fx.Shade.Hulls(World, Eye);
            foreach (var s in World.Structures.Values) Fx.Shade.Structure(World, s, Eye); foreach (var p in World.Players.Values) if (p.Life != LifeState.Dead) Fx.Shade.Ape(World, p, Eye);
            var q = new Quads(4000); Fx.Build(q, Eye); FxSim.Glows(q, Look.Lights, MathF.Min(1, Vector3.Dot(Look.Daylight, new Vector3(0.21f, 0.72f, 0.07f))), World.Storm01); Quads("Fx", q.Mesh);
            float surface = OceanWaves.Height(Eye.X, Eye.Z, Now, World.Storm01);
            if (Eye.Y < surface) { Quads("Motes", Chum.Presentation.Quads.Motes(Chum.Presentation.Quads.MoteCount(Desktop))); Quads("Shafts", Chum.Presentation.Quads.Shafts(Chum.Presentation.Quads.ShaftCount(Desktop))); }
            else if (World.Storm01 > 0.4f) Quads("Rain", Chum.Presentation.Quads.Rain(Chum.Presentation.Quads.RainCount(Desktop)));
            Visor.Under(EyeUnder); if (Get("lens", 0) > 0) { Visor.Blood(Get("lens", 0)); Visor.Step(Get("dry", 0.5f)); } else Visor.Step(0);
            if (!NoVisor) Quads("Visor", Visor.Mesh);
        }

        // ------------------------------------------------------------------ gore
#if GORE
        internal GoreSim gore; GoreWorld ground;

        /// <summary>Something bloody happens, exactly as the server would announce it.</summary>
        public void Happens(EventType type, int a, int b, int c, float f, Vector3 p, Vector3 v, uint seed)
        {
            if (gore == null) { ground = new GoreWorld(World); gore = new GoreSim(Desktop ? GoreSettings.Overkill : GoreSettings.Quest, ground) { PlaceOnBody = (m, q) => Skinning.Carry(AnimatorOf(m), q), PlaceOnHead = (m, q) => Skinning.CarryOnHead(AnimatorOf(m), q), PlaceOnApe = (id, bone) => World.Players.TryGetValue((byte)id, out var who) ? Skinning.Joint(AnimatorOf(who), bone) : null }; }
            ground.Time = World.Time; gore.Handle(new GameEvent { Type = type, Time = World.Time, A = a, B = b, C = c, F = f, P = p, V = v, Seed = seed }, World);
        }

        void StepGore(float dt)
        {
            if (gore == null) return;
            ground.Time = World.Time; gore.Eye = Eye; gore.Update(World, World.Time, dt);
            if (gore.OnLens > 0.01f) { Visor.Blood(gore.OnLens); gore.OnLens = 0; }
        }

        void Gore()
        {
            if (gore == null) return;
            var q = new Quads(4000); GoreDraw.Droplets(gore.Droplets, gore.DropletCount, q); Quads("Blood", q.Mesh);
            var on = GoreDraw.NewSplats(gore.Splats.Length); GoreDraw.Splats(gore.Splats, gore.SplatCount, ground, on); Quads("Splat", on);
            if (gore.GutCount + gore.SinewCount > 0) { var g = GoreDraw.NewGuts(gore); GoreDraw.Guts(gore, g); Quads("Guts", g); }
            if (gore.Ink.StrandCount > 0) { q.Clear(); gore.Ink.Build(q); Quads("Ink", q.Mesh); }
            var some = new GorePiece[GoreMeshes.MostPieces]; var all = new List<(GorePiece Piece, Vector4 Look)>();
            for (int i = 0; i < gore.ChunkCount; i++) for (int k = 0, n = GoreDraw.Pieces(gore.Chunks[i], gore.Limbs.Poses, some); k < n; k++) all.Add((some[k], GoreDraw.Look(gore.Chunks[i])));
            foreach (var set in all.GroupBy(x => x.Piece.Mesh))
                Rigid(GoreMeshes.Names[set.Key], set.Select(x => x.Piece.At).ToList(), 0, null, new Dictionary<string, object> { ["instanceValues"] = new Dictionary<string, Vector4[]> { ["_Chunk"] = set.Select(x => x.Look).ToArray(), ["_Hinge"] = set.Select(x => x.Piece.Hinge).ToArray(), ["_Bend"] = set.Select(x => x.Piece.Bend).ToArray() } });
            Console.WriteLine($"  gore: {gore.DropletCount} drops, {gore.ChunkCount} chunks, {gore.SplatCount} splats, {gore.GutCount} guts, {gore.CloudCount} clouds, {gore.Ink.StrandCount} strands, {gore.SinewCount} sinews");
        }
#else
        public void Happens(EventType type, int a, int b, int c, float f, Vector3 p, Vector3 v, uint seed) { }
        void StepGore(float dt) { }
        void Gore() { }
#endif

        // ------------------------------------------------------------------ boards
        readonly List<Action> boards = new List<Action>();
#if UI
        UiPainter painter; UiMeshBuilder builder;
        public UiPainter Painter { get { if (painter == null) { var atlas = new UiFontAtlas(File.ReadAllBytes(Path.Combine(Out.Resources, "Textures/Ui/ui_metrics.bytes"))); painter = new UiPainter(atlas); builder = new UiMeshBuilder(atlas); } return painter; } }

        /// <summary>Hangs a board in the world. draw fills the list; facing: the reader looks along its +Z.</summary>
        public void Board(Vector3 at, Quaternion facing, float scale, Action<UiPainter, UiDrawList> draw) => boards.Add(() =>
        {
            var list = new UiDrawList(); draw(Painter, list); var ui = new UiMeshData(); builder.Build(list, ui); var place = Place(at, facing, scale); int n = ui.VertexCount;
            float[] F(int width, Func<UiVertex, Vector4> of) { var a = new float[n * width]; for (int i = 0; i < n; i++) { var v = of(ui.Vertices[i]); for (int k = 0; k < width; k++) a[i * width + k] = k == 0 ? v.X : k == 1 ? v.Y : k == 2 ? v.Z : v.W; } return a; }
            int mesh = Out.Mesh(n, new[] { ("POSITION", F(3, v => new Vector4(v.Position, 0)), 3), ("TEXCOORD0", F(4, v => v.Local), 4), ("TEXCOORD1", F(4, v => v.Shape), 4), ("TEXCOORD2", F(4, v => v.Atlas), 4), ("TEXCOORD3", F(4, v => v.Fill), 4), ("TEXCOORD4", F(4, v => v.Edge), 4) }, ui.Indices, ui.IndexCount);
            Out.Draw(Materials.Find("Ui"), mesh, new[] { place }, 0, ui.IndexCount, new Dictionary<string, object> { ["centre"] = new[] { at.X, at.Y, at.Z } });
            foreach (var e in list.Elements)
            {
                if (e.Kind != UiKind.Model) continue; string name = e.Item != ItemId.None ? ItemTable.Get(e.Item).Model : e.ModelName; if (System.IO.File.Exists(System.IO.Path.Combine(Out.Resources, "Models", name + "_icon.glb"))) name += "_icon"; var model = Model(name); if (model == null) continue;
                model.Bounds(out var lo, out var hi); var tint = BoardLamp.Tint(e.Item, BoardLamp.Strength(facing, World.Hour)); Rigid(name, ItemFit.OnBoard(e, lo, hi) * place, 0, null, new Dictionary<string, object> { ["values"] = new Dictionary<string, object> { ["_Tint"] = new[] { tint.X, tint.Y, tint.Z, 1f }, ["_Glow"] = new[] { 0f, 0, 0, BoardLamp.Awake(e.Item) } } });
            }
        });
#endif
        void Boards() { foreach (var b in boards) b(); }
    }
}
