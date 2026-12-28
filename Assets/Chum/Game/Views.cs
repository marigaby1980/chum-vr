using System.Collections.Generic;
using Chum.Audio;
using Chum.Core;
using Chum.Presentation;
using Chum.Rendering;
using GorillaLocomotion;
using UnityEngine;

namespace Chum.Game
{
    /// <summary>Keeps one object in the scene for every raft, structure, item, ape, animal and rope in the world state. Holds no rules.</summary>
    public sealed class Views
    {
        sealed class Cell { public CellKind Kind; public bool Damaged; public GameObject Go; }
        sealed class RaftView { public GameObject Go; public MovingSurface Surface; public readonly Dictionary<CellCoord, Cell> Cells = new Dictionary<CellCoord, Cell>(); public int Seen; public bool Stale = true; public int Version = -1; public float Checked; }
        sealed class Built { public StructureKind Kind; public int Raft = -1; public GameObject Go, Fire; public int Lit = -1; public AudioSource Crackle; public Transform Sail, Rudder, Yaw, Pitch, Lid; public Vector3 SailScale = Vector3.one; public int Seen; }
        sealed class Loose { public string Model; public GameObject Go; public int Seen; }
        sealed class Carry { public ItemId Id; public GameObject Go, Flame; public float Size = 1; }
        sealed class Ape { public CreatureView View; public IApeAnimator Animator; public readonly Carry Left = new Carry(), Right = new Carry(), Back = new Carry(), Trunk = new Carry(); public Board Tag; public BoardSurface TagFace; public int Seen; }
        sealed class Beast { public CreatureView View; public IMonsterAnimator Animator; public int Seen; }
        sealed class Line { public RopeView View; public int Seen; }
        sealed class Flying { public GameObject Go; public Vector3 Speed; public float Until; public ItemId Id; }

        readonly Transform root; readonly Play play; readonly Boards boards; readonly Hands hands; readonly FxView fx; readonly UiMeshBuilder ui; readonly Material paper;
        readonly Dictionary<int, RaftView> rafts = new Dictionary<int, RaftView>(); readonly Dictionary<int, Built> built = new Dictionary<int, Built>(); readonly Dictionary<int, Loose> loose = new Dictionary<int, Loose>();
        readonly Dictionary<byte, Ape> apes = new Dictionary<byte, Ape>(); readonly Dictionary<int, Beast> beasts = new Dictionary<int, Beast>(); readonly Dictionary<int, Line> lines = new Dictionary<int, Line>();
        readonly List<Flying> flying = new List<Flying>(); readonly Carry[] belt = { new Carry(), new Carry(), new Carry(), new Carry() }; readonly List<int> gone = new List<int>(); readonly List<byte> left = new List<byte>(); readonly List<CellCoord> goneCells = new List<CellCoord>();
        readonly PlayerState mine = new PlayerState(); GameObject ghost; string ghostModel; Renderer[] ghostParts = new Renderer[0]; Material good, bad; int frame; float[] threw = { -10, -10 };
        /// <summary>Dying is watched from outside, head and all.</summary>
        public bool FromOutside;
        /// <summary>The eyes are on their way out, but still in there: a head round them is not drawn, or its inside fills the view.</summary>
        public bool StillInside;

        public Views(Transform root, Play play, Boards boards, Hands hands, FxView fx, UiMeshBuilder ui, Material paper) { this.root = root; this.play = play; this.boards = boards; this.hands = hands; this.fx = fx; this.ui = ui; this.paper = paper; }

        public void Clear()
        {
            foreach (var v in built.Values) Object.Destroy(v.Go); foreach (var v in rafts.Values) Object.Destroy(v.Go); foreach (var v in loose.Values) Object.Destroy(v.Go); foreach (var v in beasts.Values) Object.Destroy(v.View.gameObject); foreach (var v in lines.Values) Object.Destroy(v.View.gameObject);
            foreach (var v in apes.Values) Drop(v); foreach (var f in flying) Object.Destroy(f.Go); foreach (var b in belt) Hold(b, ItemId.None, default, default, false, false);
            built.Clear(); rafts.Clear(); loose.Clear(); beasts.Clear(); lines.Clear(); apes.Clear(); flying.Clear();
        }

        // ------------------------------------------------------------------ rafts, moved before the body is

        public MovingSurface SurfaceOf(int raft) => rafts.TryGetValue(raft, out var v) ? v.Surface : null;

        public void MoveRafts(float dt)
        {
            var w = play.World; frame++;
            foreach (var kv in w.Rafts)
            {
                var r = kv.Value;
                if (!rafts.TryGetValue(r.Id, out var v))
                {
                    var g = new GameObject("Raft " + r.Id) { layer = Layers.Locomotion }; g.transform.SetParent(root, false); g.transform.SetPositionAndRotation(r.Position.ToUnity(), r.Rotation.ToUnity());
                    var body = g.AddComponent<Rigidbody>(); body.isKinematic = true; body.interpolation = RigidbodyInterpolation.None; rafts[r.Id] = v = new RaftView { Go = g, Surface = g.AddComponent<MovingSurface>() };
                    SoundBank.Loop("raft_creak_loop", g.transform, 0.35f, 16);
                }
                v.Seen = frame; if (v.Version != r.Version || play.Time - v.Checked > 0.5f) { v.Version = r.Version; v.Checked = play.Time; Cells(v, r); }
                v.Surface.MoveTo(r.Position.ToUnity(), r.Rotation.ToUnity(), dt);
            }
            gone.Clear(); foreach (var kv in rafts) if (kv.Value.Seen != frame) gone.Add(kv.Key);
            foreach (int id in gone)
            {
                foreach (var b in built.Values) if (b.Raft == id && b.Go != null) { b.Go.transform.SetParent(root, true); b.Raft = -1; } // it may have moved to the other half
                Object.Destroy(rafts[id].Go); rafts.Remove(id);
            }
        }

        void Cells(RaftView v, RaftState r)
        {
            var box = new Bounds(); bool first = true;
            foreach (var kv in r.Cells)
            {
                bool hurt = kv.Value.Health01 < 0.5f; if (!v.Cells.TryGetValue(kv.Key, out var c)) v.Cells[kv.Key] = c = new Cell();
                if (c.Go == null || c.Kind != kv.Value.Kind || c.Damaged != hurt)
                {
                    if (c.Go != null) Object.Destroy(c.Go); c.Kind = kv.Value.Kind; c.Damaged = hurt; string model = CellTable.Get(c.Kind).Model; if (hurt && ModelLibrary.Prefab(model + "_damaged") != null) model += "_damaged";
                    c.Go = new GameObject("Cell") { layer = Layers.Locomotion }; c.Go.transform.SetParent(v.Go.transform, false); c.Go.transform.localPosition = kv.Key.LocalCentre.ToUnity(); Look.Spawn(model, c.Go.transform);
                    var deck = c.Go.AddComponent<BoxCollider>(); deck.size = new Vector3(Tuning.CellSize, Tuning.DeckThickness, Tuning.CellSize); deck.center = new Vector3(0, -Tuning.DeckThickness / 2, 0);
                }
                var at = new Bounds(kv.Key.LocalCentre.ToUnity() + new Vector3(0, 1.4f, 0), new Vector3(Tuning.CellSize, 3.4f, Tuning.CellSize)); if (first) { box = at; first = false; } else box.Encapsulate(at);
            }
            v.Surface.localBounds = box; if (v.Cells.Count == r.Cells.Count) return;
            goneCells.Clear(); foreach (var kv in v.Cells) if (!r.Cells.ContainsKey(kv.Key)) goneCells.Add(kv.Key);
            foreach (var c in goneCells) { Object.Destroy(v.Cells[c].Go); v.Cells.Remove(c); }
        }

        // ------------------------------------------------------------------ everything else, once the body is where it is

        public void Step(BodyPose body, in PlayerPose pose, double now, float dt)
        {
            var w = play.World; fx.Shade.Hulls(w, body.Head); Structures(w, body.Head); Items(w, body, dt); Beasts(w, now, dt, body); Apes(w, body, pose, now, dt); Lines(w, body); Ghost();
        }

        void Structures(WorldState w, System.Numerics.Vector3 eye)
        {
            foreach (var kv in w.Structures)
            {
                var s = kv.Value; if (!built.TryGetValue(s.Id, out var v)) built[s.Id] = v = new Built();
                if (v.Go == null || v.Kind != s.Kind)
                {
                    if (v.Go != null) Object.Destroy(v.Go); v.Kind = s.Kind; v.Raft = -1; string model = StructureTable.Get(s.Kind).Model; v.Go = Look.Spawn(model, root); v.Fire = null; v.Lit = -1;
                    v.Sail = Look.Find(v.Go.transform, "sail"); v.Rudder = Look.Find(v.Go.transform, "rudder"); v.Yaw = Look.Find(v.Go.transform, "yaw"); v.Pitch = Look.Find(v.Go.transform, "pitch"); v.Lid = Look.Find(v.Go.transform, "lid"); if (v.Sail != null) v.SailScale = v.Sail.localScale;
                    Solid(v.Go, model, s.Kind);
                }
                v.Seen = frame; int raft = s.RaftId != 0 && rafts.ContainsKey(s.RaftId) ? s.RaftId : 0;
                if (v.Raft != raft) { v.Go.transform.SetParent(raft != 0 ? rafts[raft].Go.transform : root, false); v.Raft = raft; }
                if (raft != 0 || s.RaftId == 0) { v.Go.transform.localPosition = s.Position.ToUnity(); v.Go.transform.localRotation = s.Rotation.ToUnity(); } else v.Go.transform.SetPositionAndRotation(w.WorldPosition(s).ToUnity(), w.WorldRotation(s).ToUnity());
                var r = raft != 0 ? w.Rafts[raft] : null; fx.Shade.Structure(w, s, eye);
                if (v.Sail != null && r != null) v.Sail.localScale = new Vector3(v.SailScale.x, v.SailScale.y * Mathf.Lerp(0.14f, 1, r.SailSet), v.SailScale.z);
                if (v.Rudder != null && r != null) v.Rudder.localRotation = Quaternion.AngleAxis(-35 * r.Rudder, Vector3.up);
                if (v.Yaw != null) v.Yaw.localRotation = Quaternion.AngleAxis(s.ValueA * Mathf.Rad2Deg, Vector3.up); if (v.Pitch != null) v.Pitch.localRotation = Quaternion.AngleAxis(-s.ValueB * Mathf.Rad2Deg, Vector3.right);
                if (v.Lid != null) v.Lid.localRotation = Quaternion.Slerp(v.Lid.localRotation, Quaternion.AngleAxis(boards.OpenChest != 0 && boards.OpenChest == s.ContainerId ? -75 : 0, Vector3.right), 0.2f);
                // A lantern post has a gland in it, not a fire.
                if (s.Kind == StructureKind.LanternPost && v.Lit != (s.Active ? 1 : 0)) { v.Lit = s.Active ? 1 : 0; ChumMaterials.Wake(v.Go, v.Lit); }
                bool burns = s.Active && (s.Kind == StructureKind.Campfire || s.Kind == StructureKind.Forge || s.Kind == StructureKind.Idol);
                if (burns && v.Fire == null) { Lever.Of(s.Kind, out var at); v.Fire = fx.Attach(FxKind.FireFlame, v.Go.transform, s.Kind == StructureKind.Idol ? new Vector3(0, 1.6f, 0) : at.At.ToUnity(), s.Kind == StructureKind.Idol ? 4 : 1); v.Crackle = SoundBank.Loop("fire_loop", v.Fire.transform, 0.7f, 14); }
                else if (!burns && v.Fire != null) { Object.Destroy(v.Fire); v.Fire = null; }
            }
            gone.Clear(); foreach (var kv in built) if (kv.Value.Seen != frame) gone.Add(kv.Key);
            foreach (int id in gone) { if (built[id].Go != null) Object.Destroy(built[id].Go); built.Remove(id); }
        }

        // What hands can push against. A mast is a pole, not the size of its sail; a ladder and a fire are nothing to bump into.
        static void Solid(GameObject g, string model, StructureKind kind)
        {
            if (kind == StructureKind.Ladder || kind == StructureKind.Campfire || kind == StructureKind.SpikeRam) return;
            var solid = new GameObject("Solid") { layer = Layers.Locomotion }; solid.transform.SetParent(g.transform, false); var mesh = ModelLibrary.CollisionMesh(model);
            if (mesh != null) { solid.AddComponent<MeshCollider>().sharedMesh = mesh; return; }
            if (kind == StructureKind.Mast) { var c = solid.AddComponent<CapsuleCollider>(); c.radius = 0.12f; c.height = 4.4f; c.center = new Vector3(0, 2.2f, 0); return; }
            var size = Look.Size(model, g); var box = solid.AddComponent<BoxCollider>(); box.center = size.center; box.size = size.size;
        }

        static string ModelOf(WorldItemState i) => i.ContainerId == 0 ? ItemTable.Get(i.Stack.Id)?.Model : i.ContainerKind == ContainerKind.ChumBag ? "chum_bag" : i.ContainerKind == ContainerKind.FlotsamBarrel ? "flotsam_barrel" : "flotsam_crate";

        void Items(WorldState w, BodyPose body, float dt)
        {
            var eye = body.Head; int wanted = hands.Left.Target.Kind == GrabKind.Item || hands.Left.Target.Kind == GrabKind.Container ? hands.Left.Target.Id : -1, wantedToo = hands.Right.Target.Kind == GrabKind.Item || hands.Right.Target.Kind == GrabKind.Container ? hands.Right.Target.Id : -1;
            foreach (var kv in w.Items)
            {
                var i = kv.Value; string model = ModelOf(i); if (string.IsNullOrEmpty(model)) continue; var at = w.WorldPosition(i); bool near = System.Numerics.Vector3.DistanceSquared(at, eye) < 80 * 80 && !play.Carried.TakenItems.Contains(i.Id);
                if (!loose.TryGetValue(i.Id, out var v)) { if (!near) continue; loose[i.Id] = v = new Loose(); Landed(i); }
                v.Seen = frame; if (v.Go == null || v.Model != model) { if (v.Go != null) Object.Destroy(v.Go); v.Model = model; v.Go = Look.Spawn(model, root); if (i.ContainerId == 0) Glow(v.Go, i.Stack.Id); }
                if (v.Go.activeSelf != near) v.Go.SetActive(near); if (!near) continue;
                v.Go.transform.SetPositionAndRotation(at.ToUnity(), w.WorldRotation(i).ToUnity());
                // What a hand would take swells a little and breathes.
                v.Go.transform.localScale = Vector3.one * (i.Id == wanted || i.Id == wantedToo ? 1.1f + 0.05f * Mathf.Sin(play.Time * 9) : 1);
            }
            gone.Clear(); foreach (var kv in loose) if (kv.Value.Seen != frame) gone.Add(kv.Key); foreach (int id in gone) { Object.Destroy(loose[id].Go); loose.Remove(id); }

            // Your own throw leaves the hand at once; the server's item takes over when it turns up.
            for (int h = 0; h < 2; h++)
            {
                var g = hands[h]; if (g.ThrownAt <= threw[h]) continue; threw[h] = g.ThrownAt; var c = play.Me != null && apes.TryGetValue(play.Me.Id, out var me) ? h == 0 ? me.Left : me.Right : null; if (c?.Go == null) continue;
                c.Go.transform.SetParent(root, true); c.Go.transform.localScale = Vector3.one; flying.Add(new Flying { Go = c.Go, Id = c.Id, Speed = g.Motion.Throw(out _).ToUnity(), Until = play.Time + 0.35f }); c.Go = null; c.Id = ItemId.None;
            }
            for (int i = flying.Count - 1; i >= 0; i--) { var f = flying[i]; if (play.Time > f.Until || f.Go == null) { if (f.Go != null) Object.Destroy(f.Go); flying.RemoveAt(i); continue; } f.Speed += Physics.gravity * dt; f.Go.transform.position += f.Speed * dt; }
        }

        void Landed(WorldItemState i) { if (play.Me == null || (i.ThrownBy != play.Me.Id && i.OwnerId != play.Me.Id)) return; for (int k = 0; k < flying.Count; k++) if (flying[k].Id == i.Stack.Id) { flying[k].Until = -1; return; } }

        /// <summary>For the gore: where a spot on an animal's skin is right now, and where one between its teeth is.</summary>
        public System.Numerics.Vector3 OnBody(MonsterState m, System.Numerics.Vector3 bind) => beasts.TryGetValue(m.Id, out var v) && v.Seen > 0 ? Skinning.Carry(v.Animator, bind) : m.Position + System.Numerics.Vector3.Transform(bind * m.Scale, m.Rotation);
        public System.Numerics.Vector3 OnHead(MonsterState m, System.Numerics.Vector3 bind) => beasts.TryGetValue(m.Id, out var v) && v.Seen > 0 ? Skinning.CarryOnHead(v.Animator, bind) : m.Position + System.Numerics.Vector3.Transform(bind * m.Scale, m.Rotation);

        /// <summary>And where a joint of a player's body is, for the arms and legs of one that is torn in two.</summary>
        public System.Numerics.Vector3? OnApe(int player, string bone) => apes.TryGetValue((byte)player, out var v) && v.Seen > 0 ? Skinning.Joint(v.Animator, bone) : null;

        void Beasts(WorldState w, double now, float dt, BodyPose body)
        {
            // Whoever watches their own body should be able to see it: what gets in between is drawn beside it.
            bool watching = FromOutside && play.Me != null && play.Me.Life == LifeState.Dying; var mine = watching ? play.Me.Pose.Head - System.Numerics.Vector3.UnitY * SimTuning.BodyBelowHead : default;
            foreach (var kv in w.Monsters)
            {
                var m = kv.Value; var def = MonsterTable.Get(m.Kind); if (def == null) continue;
                if (!beasts.TryGetValue(m.Id, out var v)) { beasts[m.Id] = v = new Beast { View = CreatureView.Create(def.Model, root) }; v.Animator = CreatureAnimators.Monster(m.Kind, v.View.Skeleton); }
                v.Seen = frame; v.Animator.Update(m, w, now, dt); if (v.Animator is MonsterAnimator a) a.StepAside(body.Head, mine, watching, dt); v.View.Apply(v.Animator, m.Wounds, now);
            }
            gone.Clear(); foreach (var kv in beasts) if (kv.Value.Seen != frame) gone.Add(kv.Key); foreach (int id in gone) { Object.Destroy(beasts[id].View.gameObject); beasts.Remove(id); }
        }

        void Apes(WorldState w, BodyPose body, in PlayerPose pose, double now, float dt)
        {
            foreach (var kv in w.Players)
            {
                var p = kv.Value; bool me = play.Me != null && p.Id == play.Me.Id, own = me && !FromOutside;
                if (!apes.TryGetValue(p.Id, out var v)) { apes[p.Id] = v = new Ape { View = CreatureView.Create("ape", root) }; v.Animator = CreatureAnimators.Ape(v.View.Skeleton); }
                v.Seen = frame; bool hidden = !me && boards.Hides(p.Pose.Head, body), there = p.Life != LifeState.Dead && !hidden; if (v.View.gameObject.activeSelf != there) v.View.gameObject.SetActive(there);
                if (!there) { Hold(v.Left, ItemId.None, default, default, false, false); Hold(v.Right, ItemId.None, default, default, false, false); if (v.TagFace != null) { v.Tag.Open = false; v.TagFace.Show(); } continue; }
                if (me) { Copy(p, mine); if (own) mine.Pose = pose; mine.HeldL = play.Inv.Hands[0]; mine.HeldR = play.Inv.Hands[1]; p = mine; }
                fx.Shade.Ape(w, p, body.Head); v.Animator.Update(p, w, now, dt, own); v.View.SetApe(p.FurColor, p.LostLimbs, own || me && StillInside); v.View.Apply(v.Animator, p.Wounds, now);
                InHand(v.Left, p.HeldL, true, p, own && boards.PackOpen); InHand(v.Right, p.HeldR, false, p, own && boards.PackOpen);
                Wear(v.Back, p.WornBack, v.View, "chest", new Vector3(0, 0.02f, -0.12f), own); Wear(v.Trunk, p.WornBody, v.View, "chest", Vector3.zero, own);
                if (me) continue;
                v.Tag ??= new Board(BoardId.TagRight); float far = System.Numerics.Vector3.Distance(p.Pose.Head, body.Head); bool readable = far < 14 && p.Life == LifeState.Alive;
                boards.Label(v.Tag, p.Pose.Head + new System.Numerics.Vector3(0, 0.24f, 0), readable ? p.Loudness > 0.08f ? "»" : "" : null, p.Name, UiTheme.Lighter(p.FurColor, 0.45f), body); if (v.TagFace == null) v.TagFace = BoardSurface.Create(root, v.Tag, ui, paper); v.TagFace.Show();
            }
            left.Clear(); foreach (var kv in apes) if (kv.Value.Seen != frame) left.Add(kv.Key); foreach (byte id in left) { Drop(apes[id]); apes.Remove(id); }
            // Your own holsters hang where your hands find them. While a board shows what is in them, nothing hangs in front of it.
            for (int i = 0; i < belt.Length; i++)
            {
                var s = play.Alive ? play.Inv.Belt[i] : default; var zone = BodyZones.OfBelt(i); var turn = body.HeadRotation; var at = s.IsEmpty ? default : BodyZones.Centre(zone, body.Head, turn);
                Hold(belt[i], s.Id, at.ToUnity(), BodyZones.Facing(turn).ToUnity() * Quaternion.Euler(zone == BodyZone.Sling ? 0 : 165, 0, zone == BodyZone.Chest ? 60 : zone == BodyZone.Sling ? 25 : 0), !s.IsEmpty && !boards.PackOpen, false);
            }
        }

        /// <summary>What your own hand holds, as it is drawn. Null for an empty hand.</summary>
        public Transform Holding(int hand) { if (play.Me == null || !apes.TryGetValue(play.Me.Id, out var me)) return null; var c = hand == 0 ? me.Left : me.Right; return c.Go != null ? c.Go.transform : null; }

        static void Copy(PlayerState from, PlayerState to)
        {
            to.Id = from.Id; to.Name = from.Name; to.FurColor = from.FurColor; to.Pose = from.Pose; to.Life = from.Life; to.LifeChangedAt = from.LifeChangedAt; to.Health = from.Health; to.Bleeding = from.Bleeding; to.LostLimbs = from.LostLimbs; to.Hunt = from.Hunt; to.HuntMeter = from.HuntMeter;
            to.WornBack = from.WornBack; to.WornBody = from.WornBody; to.Loudness = from.Loudness; to.GrabbedBy = from.GrabbedBy; to.Wounds.Clear(); to.Wounds.AddRange(from.Wounds);
        }

        void InHand(Carry c, in ItemStack s, bool isLeft, PlayerState p, bool small)
        {
            bool arm = (p.LostLimbs & (isLeft ? LimbFlags.ArmLeft : LimbFlags.ArmRight)) == 0; ApeHands.ItemPose(isLeft, isLeft ? p.Pose.HandL : p.Pose.HandR, isLeft ? p.Pose.HandLRot : p.Pose.HandRRot, s.Id, out var at, out var turn);
            Hold(c, arm ? s.Id : ItemId.None, at.ToUnity(), turn.ToUnity(), arm && !s.IsEmpty, HeldLight.IsLit(s) && s.Id == ItemId.Torch || Fuse.IsLit(s), small);
        }

        // What the hands hold shrinks to the size of a pocket while a board is open: a spear across the pockets hides them, but you want to see what you carry.
        const float InPocket = 0.055f;

        static void Glow(GameObject g, ItemId id) { if (id == ItemId.Lantern || id == ItemId.GlowGland) ChumMaterials.Wake(g, id == ItemId.Lantern ? 1 : 0.4f); }

        void Hold(Carry c, ItemId id, Vector3 at, Quaternion turn, bool on, bool burning, bool small = false)
        {
            if (!on) id = ItemId.None;
            if (c.Id != id) { if (c.Go != null) Object.Destroy(c.Go); c.Go = c.Flame = null; c.Id = id; if (id != ItemId.None) { c.Go = Look.Spawn(ItemTable.Get(id)?.Model, root); Glow(c.Go, id); c.Size = 0; } }
            if (c.Go == null) return; c.Go.transform.SetPositionAndRotation(at, turn);
            float full = 1; if (small) { var b = Look.Size(ItemTable.Get(id).Model, c.Go).size; full = Mathf.Min(1, InPocket / Mathf.Max(0.01f, Mathf.Max(b.x, Mathf.Max(b.y, b.z)))); }
            c.Size = c.Size == 0 ? full : Mathf.Lerp(c.Size, full, 1 - Mathf.Exp(-14 * play.Dt)); c.Go.transform.localScale = Vector3.one * c.Size;
            if (burning && c.Flame == null) c.Flame = fx.Attach(c.Id == ItemId.Torch ? FxKind.FireFlame : FxKind.Sparks, c.Go.transform, new Vector3(0, ItemTable.Get(c.Id).Reach, 0), 0.35f); else if (!burning && c.Flame != null) { Object.Destroy(c.Flame); c.Flame = null; }
        }

        void Wear(Carry c, ItemId id, CreatureView on, string bone, Vector3 offset, bool own)
        {
            if (c.Id == id) return; if (c.Go != null) Object.Destroy(c.Go); c.Go = null; c.Id = id; if (id == ItemId.None) return;
            c.Go = Look.Spawn(ItemTable.Get(id)?.Model, on.Bone(bone) ?? on.transform); c.Go.transform.localPosition = offset;
        }

        void Drop(Ape v)
        {
            foreach (var c in new[] { v.Left, v.Right, v.Back, v.Trunk }) if (c.Go != null) Object.Destroy(c.Go);
            Object.Destroy(v.View.gameObject); if (v.TagFace != null) Object.Destroy(v.TagFace.gameObject);
        }

        void Lines(WorldState w, BodyPose body)
        {
            foreach (var kv in w.Tethers)
            {
                var t = kv.Value; if (!w.Items.TryGetValue(t.ItemEntity, out var item)) continue;
                if (!lines.TryGetValue(t.Id, out var v)) lines[t.Id] = v = new Line { View = RopeView.Create(root) };
                System.Numerics.Vector3 from; if (t.TiedToStructure != 0 && w.Structures.TryGetValue(t.TiedToStructure, out var s)) from = w.WorldPosition(s) + new System.Numerics.Vector3(0, 0.5f, 0);
                else if (play.Me != null && t.Player == play.Me.Id) from = body.Palm[(int)t.Hand]; else if (w.Players.TryGetValue(t.Player, out var p)) from = t.Hand == Hand.Left ? p.Pose.HandL : p.Pose.HandR; else continue;
                v.Seen = frame; v.View.Set(from.ToUnity(), w.WorldPosition(item).ToUnity(), t.RestLength, t.Tension01);
            }
            gone.Clear(); foreach (var kv in lines) if (kv.Value.Seen != frame) gone.Add(kv.Key); foreach (int id in gone) { Object.Destroy(lines[id].View.gameObject); lines.Remove(id); }
        }

        void Ghost()
        {
            var g = hands.Ghost; bool on = g.Show && !string.IsNullOrEmpty(g.Model); if (!on) { if (ghost != null && ghost.activeSelf) ghost.SetActive(false); return; }
            if (ghostModel != g.Model || ghost == null) { if (ghost != null) Object.Destroy(ghost); ghostModel = g.Model; ghost = Look.Spawn(g.Model, root); ghostParts = ghost.GetComponentsInChildren<Renderer>(true); }
            if (good == null) { var shader = Shader.Find("Chum/Ghost"); good = new Material(shader); bad = new Material(shader); good.SetVector("_Tint", new Vector4(0.036f, 0.63f, 0.49f, 0.55f)); bad.SetVector("_Tint", new Vector4(1f, 0.10f, 0.076f, 0.55f)); }
            if (!ghost.activeSelf) ghost.SetActive(true); ghost.transform.SetPositionAndRotation(g.Position.ToUnity(), g.Rotation.ToUnity()); ghost.transform.localScale = Vector3.one * 1.01f;
            foreach (var r in ghostParts) { var m = g.Good ? good : bad; if (r.sharedMaterial != m) { var all = r.sharedMaterials; for (int i = 0; i < all.Length; i++) all[i] = m; r.sharedMaterials = all; } }
        }
    }
}
