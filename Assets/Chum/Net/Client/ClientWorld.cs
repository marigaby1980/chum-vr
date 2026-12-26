using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>
    /// One client's mirror of the server's world. Snapshots say where things were, frames say what exists and what happened;
    /// both are kept until RenderTime gets there, so everything in State belongs to the same moment. Rafts are placed first
    /// and whatever rides on them is resolved through them, so nothing shivers on a moving deck.
    /// </summary>
    sealed class ClientWorld
    {
        public readonly WorldState State = new WorldState();
        public readonly Inventory Inventory = new Inventory();
        public readonly ServerClock Clock = new ServerClock();
        public byte LocalId;
        public bool Joined { get; private set; }
        public uint CommandsDone { get; private set; }

        /// <summary>Set once the server has sent something that makes no sense. Nothing after that can be trusted.</summary>
        public bool Broken { get; private set; }

        public event Action<GameEvent> EventPlayed;
        public event Action InventoryChanged;
        /// <summary>The whole island is here and so is the local player.</summary>
        public event Action Arrived;

        readonly Dictionary<int, Track<RaftSample>> rafts = new Dictionary<int, Track<RaftSample>>();
        readonly Dictionary<int, Track<PlayerPose>> bodies = new Dictionary<int, Track<PlayerPose>>();
        readonly Dictionary<int, Track<VitalsSample>> vitals = new Dictionary<int, Track<VitalsSample>>();
        readonly Dictionary<int, Track<MonsterSample>> monsters = new Dictionary<int, Track<MonsterSample>>();
        readonly Dictionary<int, Track<ItemSample>> items = new Dictionary<int, Track<ItemSample>>();
        readonly Track<SkySample> sky = new Track<SkySample>();
        const int MaxTracks = 4096;

        struct Waiting { public double Time; public byte[] Data; public int Length; }
        readonly Queue<Waiting> frames = new Queue<Waiting>();
        readonly Stack<byte[]> spare = new Stack<byte[]>();
        readonly List<GameEvent> later = new List<GameEvent>();
        const int MaxWaiting = 1500;
        const double StaleEvent = 3;
        uint frameSeq;
        double frameTime = double.NegativeInfinity;
        bool containersChanged;
        double lastTidy;
        Exception handlerFailure;

        public PlayerState LocalPlayer => Joined && State.Players.TryGetValue(LocalId, out var p) ? p : null;

        public void SetNodes(int count) { State.Nodes = new NodeState[count]; Array.Fill(State.Nodes, StateCodec.Untouched); }

        // ------------------------------------------------------------------ arriving

        /// <summary>A numbered frame, or the copy of one that rode along in a snapshot. data starts after the message byte.</summary>
        public void ReceiveFrame(ReadOnlySpan<byte> data, bool copy)
        {
            var r = new NetReader(data);
            uint seq = r.UInt(); double time = r.Double();
            if (r.Failed) { Broken = true; return; }
            if ((int)(seq - frameSeq) <= 0) return;                 // had it
            if (seq != frameSeq + 1) { if (!copy) Broken = true; return; } // a copy that got ahead of one still on its way
            if (time < frameTime) { Broken = true; return; }
            frameSeq = seq; frameTime = time;

            bool hasMore = false, bag = false; uint done = CommandsDone;
            while (r.BitsLeft >= 24)
            {
                var kind = (Block)r.Byte(); int length = r.UShort();
                var part = new NetReader(r.Bytes(length));
                if (r.Failed) { Broken = true; return; }
                switch (kind)
                {
                    case Block.Inventory: ActionCodec.ReadChanges(ref part, Inventory); bag = true; break;
                    case Block.Containers: bag = true; ReadContainer(ref part); break;
                    case Block.CommandsDone: done = part.UInt(); bag = true; break;
                    default: hasMore = true; break;
                }
                if (part.Failed) { Broken = true; return; }
            }
            CommandsDone = done;
            if (bag)
            {
                HoldInventory();
                try { InventoryChanged?.Invoke(); } catch (Exception x) { handlerFailure ??= x; }
            }
            if (!hasMore) return;

            byte[] keep = data.Length <= Protocol.MaxMessageBytes && spare.Count > 0 ? spare.Pop() : new byte[Math.Max(data.Length, Protocol.MaxMessageBytes)];
            data.CopyTo(keep);
            frames.Enqueue(new Waiting { Time = time, Data = keep, Length = data.Length });
            if (!Clock.Started) Clock.Arrived(time);
            // Asleep for minutes with the server still talking: keep up without holding on to all of it.
            while (frames.Count > MaxWaiting && !Broken) PlayFrame(frames.Dequeue(), double.PositiveInfinity);
        }

        void ReadContainer(ref NetReader r)
        {
            if (!r.Bool()) { State.Containers.Remove(r.VarInt()); return; }
            if (State.Containers.Count >= 64) r.Fail(); else ActionCodec.Container(ref r, State.Containers);
        }

        /// <summary>The wearer's own hands show what the inventory says, without waiting for RenderTime.</summary>
        void HoldInventory()
        {
            if (!State.Players.TryGetValue(LocalId, out var me)) return;
            me.HeldL = Inventory.Hands[0]; me.HeldR = Inventory.Hands[1]; me.WornBack = Inventory.Worn[0].Id; me.WornBody = Inventory.Worn[1].Id;
        }

        /// <summary>The part of a snapshot packet after its header. False if it was damaged.</summary>
        public bool ReceiveMotion(ref NetReader r, double time)
        {
            while (true)
            {
                var kind = (Moving)r.Bits(3);
                if (r.Failed) return false;
                if (kind == Moving.End) return true;
                int id = r.VarInt();
                switch (kind)
                {
                    case Moving.Raft: MotionCodec.Read(ref r, out RaftSample raft); if (!r.Failed) HearRaft(id, time, raft); break;
                    case Moving.Body: MotionCodec.Read(ref r, out PlayerPose body); if (!r.Failed && id != LocalId) HearBody(id, time, body); break;
                    case Moving.Vitals: MotionCodec.ReadVitals(ref r, out var v); if (!r.Failed) Hear(vitals, id, time, v); break;
                    case Moving.Monster: MotionCodec.Read(ref r, time, out var m); if (!r.Failed) HearMonster(id, time, m); break;
                    case Moving.Item: MotionCodec.Read(ref r, out ItemSample i); if (!r.Failed) HearItem(id, time, i); break;
                    default: return false;
                }
                if (r.Failed) return false;
            }
        }

        public void ReceiveSky(double time, in SkySample s) => sky.Add(time, s);

        static void Hear<T>(Dictionary<int, Track<T>> tracks, int id, double time, in T sample, bool resting = false) where T : struct
        {
            if (!tracks.TryGetValue(id, out var track))
            {
                if (tracks.Count >= MaxTracks) return;
                tracks[id] = track = new Track<T>();
            }
            track.Add(time, sample, resting);
        }

        // New data can show that what was drawn last frame was a wrong guess. Rather than snapping, the difference is kept as
        // Slip and Twist and faded out. Differences too big to be a guess are real: those do jump.
        const float Teleport = 5;

        bool Guessed<T>(Dictionary<int, Track<T>> tracks, int id, double time, out Track<T> track) where T : struct =>
            tracks.TryGetValue(id, out track) && track.Count > 0 && (Clock.RenderTime > track.Newest || time < track.Newest);

        static void Slipped<T>(Track<T> track, Vector3 shown, Vector3 right) where T : struct
        {
            track.Slip += shown - right;
            if (track.Slip.LengthSquared() > Teleport * Teleport) { track.Slip = Vector3.Zero; track.Twist = Quaternion.Identity; }
        }

        static void Twisted<T>(Track<T> track, Quaternion shown, Quaternion right) where T : struct
        {
            track.Twist = Quaternion.Normalize(track.Twist * shown * Quaternion.Conjugate(right));
            if (track.Twist.W < 0) track.Twist = Quaternion.Negate(track.Twist);
        }

        void HearRaft(int id, double time, in RaftSample sample)
        {
            bool resting = sample.Velocity == Vector3.Zero && sample.Spin == Vector3.Zero;
            if (!Guessed(rafts, id, time, out var track)) { Hear(rafts, id, time, sample, resting); return; }
            Where(track, Clock.RenderTime, out var p, out var q, out _, out _);
            track.Add(time, sample, resting);
            Where(track, Clock.RenderTime, out var p2, out var q2, out _, out _);
            Twisted(track, q, q2); Slipped(track, p, p2);
        }

        void HearMonster(int id, double time, in MonsterSample sample)
        {
            bool resting = sample.Velocity == Vector3.Zero;
            if (!Guessed(monsters, id, time, out var track)) { Hear(monsters, id, time, sample, resting); return; }
            Where(track, Clock.RenderTime, out var p, out var q, out _);
            track.Add(time, sample, resting);
            Where(track, Clock.RenderTime, out var p2, out var q2, out _);
            Twisted(track, q, q2); Slipped(track, p, p2);
        }

        void HearItem(int id, double time, in ItemSample sample)
        {
            bool resting = sample.Velocity == Vector3.Zero;
            if (!Guessed(items, id, time, out var track) || !State.Items.TryGetValue(id, out var item) || !Where(track, Clock.RenderTime, item, out var p, out var q, out _)) { Hear(items, id, time, sample, resting); return; }
            track.Add(time, sample, resting);
            if (Where(track, Clock.RenderTime, item, out var p2, out var q2, out _)) { Twisted(track, q, q2); Slipped(track, p, p2); }
        }

        void HearBody(int id, double time, in PlayerPose sample)
        {
            bool resting = sample.Velocity == Vector3.Zero;
            if (!Guessed(bodies, id, time, out var track) || !Where(track, Clock.RenderTime, out var p)) { Hear(bodies, id, time, sample, resting); return; }
            track.Add(time, sample, resting);
            if (Where(track, Clock.RenderTime, out var p2)) Slipped(track, p.Head, p2.Head);
        }

        // ------------------------------------------------------------------ once per rendered frame

        public void Advance(double dt, double localNow)
        {
            double before = Clock.RenderTime;
            Clock.Advance(dt, localNow);
            if (!Clock.Started || Broken) return;
            double now = Clock.RenderTime;
            State.Time = now;
            PlaceSky(now);
            Place(now, (float)Math.Max(0, now - before));

            // Until the whole island is there nothing is shown, so there is nothing to wait for either.
            while (frames.Count > 0 && (frames.Peek().Time <= now || !Joined) && !Broken) PlayFrame(frames.Dequeue(), now);
            for (int i = 0; i < later.Count; i++)
                if (later[i].Time <= now) { var e = later[i]; later.RemoveAt(i--); Raise(e); }
            if (now - lastTidy > 5) { lastTidy = now; Tidy(now); }

            // A handler that throws must not leave half a tick applied, so its exception waits until here.
            if (handlerFailure != null) { var e = handlerFailure; handlerFailure = null; System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw(); }
        }

        void PlayFrame(in Waiting frame, double now)
        {
            var r = new NetReader(new ReadOnlySpan<byte>(frame.Data, 0, frame.Length));
            r.UInt(); r.Double();
            while (r.BitsLeft >= 24 && !Broken)
            {
                var kind = (Block)r.Byte(); int length = r.UShort();
                var part = new NetReader(r.Bytes(length));
                switch (kind)
                {
                    case Block.State: ReadState(ref part, frame.Time); break;
                    case Block.Events: ReadEvents(ref part, frame.Time, now); break;
                    case Block.Removals: ReadRemovals(ref part); break;
                    case Block.JoinDone:
                        if (State.Players.ContainsKey(LocalId)) { Joined = true; HoldInventory(); Arrived?.Invoke(); } else Broken = true;
                        break;
                }
                if (part.Failed) Broken = true;
            }
            if (frame.Data.Length == Protocol.MaxMessageBytes && spare.Count < 64) spare.Push(frame.Data);
        }

        void ReadState(ref NetReader r, double time)
        {
            bool created = false;
            while (true)
            {
                var kind = (Kind)r.Bits(3);
                if (kind == Kind.None || r.Failed) break;
                int id = r.VarInt(); bool isNew = r.Bool();
                switch (kind)
                {
                    case Kind.Raft:
                    {
                        if (!Find(ref r, State.Rafts, id, isNew, 256, out var raft)) return;
                        StateCodec.Read(ref r, raft, isNew); raft.Id = id;
                        if (isNew) Hear(rafts, id, time, new RaftSample { Position = raft.Position, Rotation = raft.Rotation, Velocity = raft.Velocity, Spin = raft.AngularVelocity });
                        break;
                    }
                    case Kind.Player:
                    {
                        if (id <= 0 || id > 255) { r.Fail(); return; }
                        if (!State.Players.TryGetValue((byte)id, out var player))
                        {
                            if (!isNew) { r.Fail(); return; }
                            State.Players[(byte)id] = player = new PlayerState();
                        }
                        var own = player.Pose;
                        StateCodec.Read(ref r, player, isNew); player.Id = (byte)id;
                        if (id == LocalId) { if (isNew && Joined) player.Pose = own; HoldInventory(); }
                        else if (isNew) { bodies.Remove(id); Hear(bodies, id, time, player.Pose); }
                        break;
                    }
                    case Kind.Monster:
                    {
                        if (!Find(ref r, State.Monsters, id, isNew, Protocol.MaxMonsters, out var m)) return;
                        StateCodec.Read(ref r, m, isNew, time); m.Id = id;
                        if (isNew) Hear(monsters, id, time, new MonsterSample { Position = m.Position, Rotation = m.Rotation, Velocity = m.Velocity, Action = m.Action, ActionStart = m.ActionStart, Rage = m.Rage01 });
                        break;
                    }
                    case Kind.Structure:
                    {
                        if (!Find(ref r, State.Structures, id, isNew, Protocol.MaxStructures, out var s)) return;
                        StateCodec.Read(ref r, s); s.Id = id;
                        break;
                    }
                    case Kind.Item:
                    {
                        if (!Find(ref r, State.Items, id, isNew, Protocol.MaxItems, out var i)) return;
                        bool moved = StateCodec.Read(ref r, i); i.Id = id;
                        if (moved)
                        {
                            if (items.TryGetValue(id, out var track)) track.ForgetBefore(time);
                            Hear(items, id, time, new ItemSample { Frame = i.Frame, FrameId = i.FrameId, Position = i.Position, Rotation = i.Rotation, Velocity = i.Velocity });
                        }
                        break;
                    }
                    case Kind.Tether:
                    {
                        if (!Find(ref r, State.Tethers, id, isNew, Protocol.MaxTethers, out var t)) return;
                        StateCodec.Read(ref r, t); t.Id = id;
                        break;
                    }
                    case Kind.Node:
                        if ((uint)id >= (uint)State.Nodes.Length) { r.Fail(); return; }
                        State.Nodes[id] = StateCodec.ReadNode(ref r);
                        break;
                }
                created |= isNew;
            }
            if (created) Place(Clock.RenderTime, 0); // events that follow may ask where the new thing is
        }

        static bool Find<T>(ref NetReader r, Dictionary<int, T> all, int id, bool isNew, int limit, out T thing) where T : class, new()
        {
            if (all.TryGetValue(id, out thing)) return true;
            if (!isNew || all.Count >= limit) { r.Fail(); return false; }
            all[id] = thing = new T();
            return true;
        }

        void ReadRemovals(ref NetReader r)
        {
            while (true)
            {
                var kind = (Kind)r.Bits(3);
                if (kind == Kind.None || r.Failed) return;
                int id = r.VarInt();
                switch (kind)
                {
                    case Kind.Raft: State.Rafts.Remove(id); rafts.Remove(id); break;
                    case Kind.Player: if (id > 0 && id < 256 && id != LocalId) { State.Players.Remove((byte)id); bodies.Remove(id); vitals.Remove(id); } break;
                    case Kind.Monster: State.Monsters.Remove(id); monsters.Remove(id); break;
                    case Kind.Structure: State.Structures.Remove(id); break;
                    case Kind.Item: State.Items.Remove(id); items.Remove(id); break;
                    case Kind.Tether: State.Tethers.Remove(id); break;
                    case Kind.RaftCells:
                        int cells = r.Count(256);
                        State.Rafts.TryGetValue(id, out var raft);
                        for (int i = 0; i < cells && !r.Failed; i++) { var at = new CellCoord((sbyte)r.Byte(), (sbyte)r.Byte()); raft?.Cells.Remove(at); }
                        break;
                }
            }
        }

        void ReadEvents(ref NetReader r, double time, double now)
        {
            while (r.Bits(3) != 0)
            {
                var e = ActionCodec.Event(ref r, time);
                if (r.Failed) return;
                if (e.Time > now + 0.001) { if (later.Count < 512) later.Add(e); }
                else if (now - e.Time < StaleEvent || StillMatters(e)) Raise(e);
            }
        }

        /// <summary>After sleeping through a stretch of the game, splashes and hits from back then stay silent.</summary>
        bool StillMatters(in GameEvent e)
        {
            switch (e.Type)
            {
                case EventType.PlayerJoined: case EventType.PlayerLeft: case EventType.PlayerRespawned: case EventType.RecipeLearned:
                case EventType.CommandRejected: case EventType.BeaconLit: case EventType.ServerNotice: return true;
                case EventType.PlayerDied: return e.A == LocalId;
                default: return false;
            }
        }

        void Raise(in GameEvent e)
        {
            try { EventPlayed?.Invoke(e); }
            catch (Exception x) { handlerFailure ??= x; }
        }

        // ------------------------------------------------------------------ interpolation

        void PlaceSky(double now)
        {
            if (!sky.Around(now, out int a, out int b, out float t, out _, out _)) return;
            var x = sky.Data[a]; var y = sky.Data[b];
            State.Hour = Blend.LerpAround(x.Hour, y.Hour, t, 24); State.Storm01 = Blend.Lerp(x.Storm01, y.Storm01, t);
            State.WindHeading = Blend.LerpAround(x.WindHeading, y.WindHeading, t, 2 * MathF.PI); State.WindSpeed = Blend.Lerp(x.WindSpeed, y.WindSpeed, t);
            State.BeaconLit = y.BeaconLit;
        }

        void Place(double now, float dt)
        {
            foreach (var raft in State.Rafts.Values) if (rafts.TryGetValue(raft.Id, out var track) && track.Count > 0) PlaceRaft(raft, track, now, dt);
            foreach (var m in State.Monsters.Values) if (monsters.TryGetValue(m.Id, out var track) && track.Count > 0) PlaceMonster(m, track, now, dt);
            foreach (var i in State.Items.Values) if (items.TryGetValue(i.Id, out var track) && track.Count > 0) PlaceItem(i, track, now, dt);
            foreach (var p in State.Players.Values)
            {
                if (p.Id != LocalId && bodies.TryGetValue(p.Id, out var track) && track.Count > 0) PlaceBody(p, track, now, dt);
                if (vitals.TryGetValue(p.Id, out var how) && how.Around(now, out int a, out int b, out float t, out _, out _))
                {
                    var x = how.Data[a]; var y = how.Data[b];
                    p.Health = Blend.Lerp(x.Health, y.Health, t); p.Hunger = Blend.Lerp(x.Hunger, y.Hunger, t); p.Thirst = Blend.Lerp(x.Thirst, y.Thirst, t);
                    p.Bleeding = Blend.Lerp(x.Bleeding, y.Bleeding, t); p.HuntMeter = Blend.Lerp(x.HuntMeter, y.HuntMeter, t); p.Loudness = Blend.Lerp(x.Loudness, y.Loudness, t);
                }
            }
        }

        static void Settle<T>(Track<T> track, float dt, ref Vector3 position, ref Quaternion rotation) where T : struct
        {
            // What is seldom heard of also gets longer to drift back into place.
            float fade = dt > 0 ? MathF.Exp(-dt / Math.Clamp(track.Gap * 0.6f, 0.09f, 0.4f)) : 1;
            if (track.Slip != Vector3.Zero) { track.Slip *= fade; if (track.Slip.LengthSquared() < 1e-8f) track.Slip = Vector3.Zero; position += track.Slip; }
            if (track.Twist.W < 0.9999999f) { track.Twist = Quaternion.Slerp(Quaternion.Identity, track.Twist, fade); rotation = Quaternion.Normalize(track.Twist * rotation); }
        }

        void PlaceRaft(RaftState raft, Track<RaftSample> track, double now, float dt)
        {
            Where(track, now, out raft.Position, out raft.Rotation, out raft.Velocity, out raft.AngularVelocity);
            Settle(track, dt, ref raft.Position, ref raft.Rotation);
        }

        static void Where(Track<RaftSample> track, double now, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out Vector3 spin)
        {
            track.Around(now, out int a, out int b, out float t, out float span, out float ahead);
            ref var x = ref track.Data[a]; ref var y = ref track.Data[b];
            if (a == b)
            {
                float s = MathF.Min(ahead, track.Patience);
                position = x.Position + x.Velocity * s; rotation = Blend.Turn(x.Rotation, x.Spin, s); velocity = x.Velocity; spin = x.Spin;
                return;
            }
            position = Blend.Along(x.Position, x.Velocity, y.Position, y.Velocity, t, span); rotation = Quaternion.Slerp(x.Rotation, y.Rotation, t);
            velocity = Vector3.Lerp(x.Velocity, y.Velocity, t); spin = Vector3.Lerp(x.Spin, y.Spin, t);
        }

        void PlaceMonster(MonsterState m, Track<MonsterSample> track, double now, float dt)
        {
            Where(track, now, out m.Position, out m.Rotation, out m.Velocity);
            Settle(track, dt, ref m.Position, ref m.Rotation);
            track.Around(now, out int a, out int b, out float t, out _, out _);
            // An action is shown from the moment it started, even if the snapshot that says so is a little ahead.
            ref var next = ref track.Data[b];
            ref var action = ref (next.ActionStart <= now ? ref next : ref track.Data[a]);
            m.Action = action.Action; m.ActionStart = action.ActionStart;
            m.Rage01 = Blend.Lerp(track.Data[a].Rage, next.Rage, t);
        }

        static void Where(Track<MonsterSample> track, double now, out Vector3 position, out Quaternion rotation, out Vector3 velocity)
        {
            track.Around(now, out int a, out int b, out float t, out float span, out float ahead);
            ref var x = ref track.Data[a]; ref var y = ref track.Data[b];
            if (a == b) { position = x.Position + x.Velocity * MathF.Min(ahead, track.Patience); rotation = x.Rotation; velocity = x.Velocity; return; }
            if (Vector3.DistanceSquared(x.Position, y.Position) > MathF.Max(Teleport * Teleport, 900 * span * span)) { position = y.Position; rotation = y.Rotation; velocity = y.Velocity; return; }
            position = Blend.Along(x.Position, x.Velocity, y.Position, y.Velocity, t, span); rotation = Quaternion.Slerp(x.Rotation, y.Rotation, t);
            velocity = Vector3.Lerp(x.Velocity, y.Velocity, t);
        }

        void PlaceItem(WorldItemState i, Track<ItemSample> track, double now, float dt)
        {
            if (!Where(track, now, i, out var position, out var rotation, out i.Velocity)) return;
            Settle(track, dt, ref position, ref rotation);
            i.Position = position; i.Rotation = rotation;
        }

        /// <summary>False when all that is known is in some other frame: the item is about to be told that it is stuck in something else.</summary>
        static bool Where(Track<ItemSample> track, double now, WorldItemState item, out Vector3 position, out Quaternion rotation, out Vector3 velocity)
        {
            track.Around(now, out int a, out int b, out float t, out float span, out _);
            ref var x = ref track.Data[a]; ref var y = ref track.Data[b];
            position = x.Position; rotation = x.Rotation; velocity = x.Velocity;
            if (x.Frame != item.Frame || x.FrameId != item.FrameId) return false;
            if (a == b || y.Frame != item.Frame || y.FrameId != item.FrameId)
            {
                float s = Math.Clamp((float)(now - track.Time[a]), 0, track.Patience);
                position += x.Velocity * s;
                if (item.Motion == ItemMotion.Flying && x.Velocity != Vector3.Zero) position.Y -= 0.5f * 9.81f * s * s;
                return true;
            }
            position = Blend.Along(x.Position, x.Velocity, y.Position, y.Velocity, t, span); rotation = Quaternion.Slerp(x.Rotation, y.Rotation, t);
            velocity = Vector3.Lerp(x.Velocity, y.Velocity, t);
            return true;
        }

        void PlaceBody(PlayerState p, Track<PlayerPose> track, double now, float dt)
        {
            if (!Where(track, now, out var pose)) return; // its raft is not here (yet, or any more): stay put
            var none = Quaternion.Identity;
            var slip = Vector3.Zero;
            Settle(track, dt, ref slip, ref none);
            pose.Head += slip; pose.HandL += slip; pose.HandR += slip;
            p.Pose = pose;
        }

        bool Where(Track<PlayerPose> track, double now, out PlayerPose pose)
        {
            track.Around(now, out int a, out int b, out float t, out _, out float ahead);
            ref var x = ref track.Data[a]; ref var y = ref track.Data[b];
            if (a == b)
            {
                if (!InWorld(x, out pose)) return false;
                var drift = pose.FrameRaft != 0 ? Vector3.Zero : pose.Velocity * MathF.Min(ahead, track.Patience);
                pose.Head += drift; pose.HandL += drift; pose.HandR += drift;
                return true;
            }
            if (x.FrameRaft == y.FrameRaft) return InWorld(Mix(x, y, t), out pose);   // blend on the deck, then place the deck
            bool from = InWorld(x, out var p), to = InWorld(y, out var q);
            pose = from && to ? Mix(p, q, t) : from ? p : q;
            return from || to;
        }

        bool InWorld(in PlayerPose p, out PlayerPose world)
        {
            world = p;
            if (p.FrameRaft == 0) return true;
            if (!State.Rafts.TryGetValue(p.FrameRaft, out var raft)) return false;
            world = MotionCodec.Off(raft, p);
            return true;
        }

        static PlayerPose Mix(in PlayerPose a, in PlayerPose b, float t)
        {
            if (Vector3.DistanceSquared(a.Head, b.Head) > Teleport * Teleport) return t < 0.5f ? a : b; // washed ashore
            var p = t < 0.5f ? a : b;
            p.Head = Vector3.Lerp(a.Head, b.Head, t); p.HandL = Vector3.Lerp(a.HandL, b.HandL, t); p.HandR = Vector3.Lerp(a.HandR, b.HandR, t);
            p.HeadRot = Quaternion.Slerp(a.HeadRot, b.HeadRot, t); p.HandLRot = Quaternion.Slerp(a.HandLRot, b.HandLRot, t); p.HandRRot = Quaternion.Slerp(a.HandRRot, b.HandRRot, t);
            p.Velocity = Vector3.Lerp(a.Velocity, b.Velocity, t);
            p.GripL = Mix(a.GripL, b.GripL, t); p.GripR = Mix(a.GripR, b.GripR, t); p.TriggerL = Mix(a.TriggerL, b.TriggerL, t); p.TriggerR = Mix(a.TriggerR, b.TriggerR, t);
            return p;
        }

        static byte Mix(byte a, byte b, float t) => (byte)(a + (b - a) * t + 0.5f);

        /// <summary>Drops what was heard about things that never came to exist here.</summary>
        void Tidy(double now)
        {
            Tidy(rafts, State.Rafts, now); Tidy(monsters, State.Monsters, now); Tidy(items, State.Items, now);
        }

        readonly List<int> tidy = new List<int>();
        void Tidy<T, S>(Dictionary<int, Track<T>> tracks, Dictionary<int, S> things, double now) where T : struct
        {
            foreach (var t in tracks) if (!things.ContainsKey(t.Key) && t.Value.Newest < now - 2) tidy.Add(t.Key);
            foreach (int id in tidy) tracks.Remove(id);
            tidy.Clear();
        }
    }
}
