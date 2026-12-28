using System;
using System.IO;
using Chum.Audio;
using Chum.Core;
using Chum.Net;
using Chum.Presentation;
using Chum.Rendering;
using Chum.Voice;
using UnityEngine;
using Num = System.Numerics;

namespace Chum.Game
{
    /// <summary>
    /// The one place where a frame happens, in this order: devices, session, rafts, the body and its physics (the Gorilla player runs right
    /// after), then hands, boards, the pose for the server, and everything that is seen, heard and felt.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class GameLoop : MonoBehaviour
    {
        IControls controls; readonly ControlFrame frame = new ControlFrame(); string settingsFile; int settingsSeen = -1;
        Play play; Boards boards; Hands hands; SessionDesk desk; FirstSteps steps; float slow = 1 / 72f; Rig rig; Views views; GoreStage gore; FxView fx; WorldView world; VisorView visor; Ambience ambience; VoiceHub voices; MicCapture mic; BoardSurface[] faces;
        readonly DesktopBody desktop = new DesktopBody(); readonly SwimModel swim = new SwimModel(); readonly TurnControl turning = new TurnControl(); readonly Blinkers blinkers = new Blinkers(); readonly WaveField waves = new WaveField(); readonly BodyPose body = new BodyPose();
        readonly PaceBook pace = new PaceBook(); readonly Board dark = new Board(BoardId.Card); DarkCard darkCard = new DarkCard(); BoardSurface darkFace; float darkFor, darkHeading;
        IClientSession heard; bool joined, landed, headUnder; float landBy; int raft, carriedBy; Num.Vector3 onRaft; float raftYaw, turned, fade = 1, fadeTo = 1, diedAt = -1, lasted, outBack; DeathCause cause; uint poseSeq; bool sinking; PlayerPose asDied; Num.Vector3 sunkFrom, eyeFrom, eyeWas; float sunkSurface, sunkFloor, deathHeading; readonly bool[] touching = new bool[2], handWet = new bool[2]; readonly Num.Vector3[] palmBefore = new Num.Vector3[2], palmLocal = new Num.Vector3[2];
        Num.Vector3 boardAt; float boardHeading;

        public Play Player => play; public Boards Boards => boards; public Hands Hands => hands; public BodyPose Body => body; public SessionDesk Desk => desk; public Rig Rig => rig; public Views Views => views; public SwimModel Swim => swim; public float Fade => fade;

        public static GameLoop Create(Transform parent, IControls controls, IDoors doors, UiFontAtlas atlas, Material paper, string settingsFile)
        {
            var g = new GameObject("Game"); g.transform.SetParent(parent, false); var loop = g.AddComponent<GameLoop>(); loop.Begin(controls, doors, atlas, paper, settingsFile); return loop;
        }

        void Begin(IControls devices, IDoors doors, UiFontAtlas atlas, Material paper, string file)
        {
            controls = devices; settingsFile = file; var settings = PlayerSettings.Fresh(Environment.TickCount);
            try { if (File.Exists(file)) PlayerSettings.Read(File.ReadAllText(file), settings); } catch (Exception e) { Debug.LogWarning("Your settings could not be read, so the usual ones are used. " + e.Message); }
            play = new Play(settings); steps = new FirstSteps(settings); play.Cards.Step = steps.Card; boards = new Boards(play, atlas); hands = new Hands(play, boards); boards.View.Headset = controls.Headset;
            rig = new Rig(transform, controls.Headset); rig.Freeze(true); fx = FxView.Create(transform); world = WorldView.Create(transform); visor = VisorView.Create(rig.Eye); ambience = Ambience.Create(transform); voices = VoiceHub.Create(transform); mic = MicCapture.Create(transform);
            var ui = new UiMeshBuilder(atlas); views = new Views(transform, play, boards, hands, fx, ui, paper); gore = new GoreStage(transform, views);
            faces = new BoardSurface[boards.All.Length]; for (int i = 0; i < faces.Length; i++) faces[i] = BoardSurface.Create(transform, boards.All[i], ui, paper);
            darkFace = BoardSurface.Create(transform, dark, ui, new Material(paper) { name = "Ui in the dark", renderQueue = 4100 }); // after the darkness, which is an overlay
            // The session board sits in the wooden frame on the mast of the wreck.
            if (CampBoard.Find(out boardAt, out var facing)) { var ahead = Num.Vector3.Transform(Num.Vector3.UnitZ, facing); boardHeading = MathF.Atan2(ahead.X, ahead.Z); boards.Nail(boardAt, facing); }
            boards.Asked = Asked; controls.HeadMoved += LateHead; desk = new SessionDesk(doors, settings, boards.View); desk.Changed += Changed; desk.Trouble += Debug.LogWarning; Apply(); desk.Start();
        }

        void OnDestroy()
        {
            if (controls != null) { controls.HeadMoved -= LateHead; controls.Close(); }
            if (heard != null) heard.EventPlayed -= Played; desk?.Dispose();
        }
        void OnApplicationPause(bool paused) { if (paused && play != null) Save(); }

        // ------------------------------------------------------------------ settings and sessions

        void Asked(SessionRequest r) { if (r.Ask == SessionAsk.Mute) { byte who = (byte)r.Index; voices.SetMuted(who, !voices.IsMuted(who)); return; } if (r.Ask == SessionAsk.Settings) { Apply(); Save(); } desk.Ask(r); }

        void Apply()
        {
            var s = play.Settings; settingsSeen = s.Version; SoundBank.MasterVolume = s.Sound; voices.Volume = s.Voices; mic.Muted = s.Mic == MicMode.Off; mic.PushToTalk = s.Mic == MicMode.PushToTalk;
        }

        public void Save() { try { File.WriteAllText(settingsFile, play.Settings.Write()); } catch (Exception e) { Debug.LogWarning("Your settings could not be saved: " + e.Message); } }

        void Changed()
        {
            if (heard != null) heard.EventPlayed -= Played;
            heard = desk.Session; play.Session = heard; mic.Session = heard; if (heard != null) heard.EventPlayed += Played;
            joined = false; diedAt = -1; sinking = false; views.FromOutside = views.StillInside = false; fade = fadeTo = 1; raft = carriedBy = 0; play.Carried.Forget(); hands.Forget(); boards.CloseAll(); views.Clear(); swim.Forget(); desktop.Forget(); gore.Forget(); rig.Freeze(true);
        }

        // ------------------------------------------------------------------ first half: the body moves

        void Update()
        {
            if (controls == null) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.05f); play.Dt = dt; play.Time += dt;
            controls.Read(frame); if (play.Settings.Version != settingsSeen) Apply();
            desk.Step(dt, play.Time, boards.Session.Current == SessionBoard.Page.Lan && NearBoard(6)); Track();
            if (!play.Live) { rig.Freeze(true); if (!string.IsNullOrEmpty(boards.View.Notice) && !play.Cards.Showing) play.Tell(Card.Note("Not there yet", boards.View.Notice, "icon_conch", 2.5f)); return; }
            if (!joined) Join();
            if (!landed && (world.Ready || play.Time > landBy)) Land();
            views.MoveRafts(dt); bool free = landed && play.Alive && play.Me.GrabbedBy == 0 && diedAt < 0; rig.Freeze(!free);
            if (free) Move(dt); else Dragged(dt);
            Physics.SyncTransforms(); if (free) Physics.Simulate(dt);
        }

        bool NearBoard(float metres) => Num.Vector3.DistanceSquared(boardAt, body.Head) < metres * metres;

        void Join()
        {
            joined = true; var p = play.Me.Pose; bool camp = Num.Vector3.DistanceSquared(p.Head, boardAt) < 400; Place(p.Head, camp ? HeadingTo(p.Head, boardAt) : BodyZones.Heading(p.HeadRot)); fade = fadeTo = 1; landed = false; landBy = play.Time + 20;
        }

        // Ground and scenery are built on worker threads. Until they stand it is dark and nobody can fall; if they never come, better a bare beach than the dark.
        void Land() { landed = true; fadeTo = 0; }

        static float HeadingTo(Num.Vector3 from, Num.Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);

        void Place(Num.Vector3 head, float heading)
        {
            float ground = WorldGen.Height(head.X, head.Z) + 0.2f; if (head.Y < ground) head.Y = ground;
            desktop.Yaw = heading; desktop.Pitch = 0; rig.Teleport(head.ToUnity(), heading); body.Head = head; raft = carriedBy = 0; swim.Forget(); hands.Forget(); for (int i = 0; i < 2; i++) { palmBefore[i] = default; touching[i] = true; }
        }

        void Track()
        {
            if (!controls.Headset) { if (!Typing()) desktop.Look(frame.Keys); rig.Head.rotation = rig.View.rotation = desktop.HeadRotation.ToUnity(); return; }
            rig.Head.localPosition = rig.View.localPosition = frame.Head.ToUnity(); rig.Head.localRotation = rig.View.localRotation = frame.HeadRotation.ToUnity();
            Hand(rig.Left, frame.Hands[0]); Hand(rig.Right, frame.Hands[1]);
        }
        static void Hand(Transform t, in HandInput h) { if (!h.Tracked) return; t.localPosition = h.Position.ToUnity(); t.localRotation = h.Rotation.ToUnity(); }
        void LateHead(Num.Vector3 at, Num.Quaternion turn) { if (rig == null || !controls.Headset) return; rig.View.localPosition = at.ToUnity(); rig.View.localRotation = turn.ToUnity(); }

        // While the board wants letters, letters are letters and not steps.
        bool Typing()
        {
            if (controls.Headset || !boards.Session.WantsText || !NearBoard(3)) return false;
            foreach (char c in frame.Typed) boards.Session.Type(c); if (frame.Erase) boards.Session.Erase(); if (frame.Enter) { var r = boards.Session.Enter(); if (r.Ask != SessionAsk.None) Asked(r); }
            if (frame.Typed.Length > 0 || frame.Erase) boards[BoardId.Session].Redraw(); var k = frame.Keys; frame.Keys = new Keys { Look = k.Look, ClickLeft = k.ClickLeft, ClickRight = k.ClickRight }; desktop.Look(frame.Keys); return true;
        }

        void Move(float dt)
        {
            var w = play.World; bool vr = controls.Headset; turned = 0;
            if (vr) { turned = turning.Step(frame.Hands[1].Stick, play.Settings, dt); if (turned != 0) rig.Walker.Turn(turned); rig.Walker.FollowSurfaces(); if (play.Settings.Turn == TurnMode.Smooth) turned /= dt; }
            else if (carriedBy != 0 && w.Rafts.TryGetValue(carriedBy, out var on)) { float yaw = BodyZones.Heading(on.Rotation), by = yaw - raftYaw; if (by > MathF.PI) by -= MathF.PI * 2; if (by < -MathF.PI) by += MathF.PI * 2; desktop.Yaw += by; rig.MoveHead(on.ToWorld(onRaft).ToUnity()); }

            var head = rig.Head.position.ToNumerics(); raft = RaftUnder(w, head); w.Rafts.TryGetValue(raft, out var deck); var carrier = deck != null ? deck.Velocity + Num.Vector3.Cross(deck.AngularVelocity, head - deck.Position) : default;
            var velocity = vr ? rig.Walker.Velocity.ToNumerics() : rig.Body.linearVelocity.ToNumerics() + carrier; float depth = WorldGen.Depth(head.X, head.Z), surface = -100; waves.Set(play.Session.RenderTime, w.Storm01); if (depth > 0) surface = waves.Height(head.X, head.Z, OceanWaves.ShoreFactor(depth));

            for (int i = 0; i < 2; i++) if (vr) { var t = i == 0 ? rig.Left : rig.Right; body.Palm[i] = t.position.ToNumerics(); }
            var root = rig.Root.rotation; var l = Swimmer(0, root, dt); var r = Swimmer(1, root, dt); var current = WorldGen.Current(head.X, head.Z);
            var after = swim.Step(head, velocity, l, r, play.Inv.Weight, InventoryOps.BreachSpeed(play.Inv), vr ? BodyZones.Heading(rig.Head.rotation.ToNumerics()) : desktop.Yaw, new Num.Vector3(current.X, 0, current.Y), surface, depth, raft != 0, vr ? default : desktop.Push(frame.Keys), !vr && desktop.Slap(frame.Keys) ? 1 : 0, play.Time, dt, out var cue);
            bool climbing = hands.Climb(body, out var move, out _);
            if (climbing)
            {
                var pull = move / dt; float speed = pull.Length(); if (speed > 8) pull *= 8 / speed; rig.Body.linearVelocity = pull.ToUnity(); if (vr) rig.Walker.Shove(Vector3.zero, 0.1f);
            }
            else if (swim.InCharge) rig.Body.linearVelocity += (after - velocity).ToUnity();
            else if (!vr) rig.Body.linearVelocity = desktop.Walk(rig.Body.linearVelocity.ToNumerics(), frame.Keys, Gap(head, deck), false, dt).ToUnity();
            if (!vr && swim.InCharge) desktop.Walk(default, frame.Keys, 100, true, dt);
            rig.Body.useGravity = vr && !climbing && !swim.InCharge; Water(cue, head, surface);
        }

        static int RaftUnder(WorldState w, Num.Vector3 head) { foreach (var kv in w.Rafts) { var p = kv.Value.ToLocal(head); if (p.Y > 0.1f && p.Y < 7 && RaftBuilding.OverDeck(kv.Value, p, 0.05f)) return kv.Key; } return 0; }

        // Decks and ground are known exactly; rays only have to find what stands on them.
        static float Gap(Num.Vector3 head, RaftState deck)
        {
            float gap = head.Y - WorldGen.Height(head.X, head.Z); if (deck != null) gap = Mathf.Min(gap, deck.ToLocal(head).Y);
            if (Physics.SphereCast(head.ToUnity(), 0.1f, Vector3.down, out var hit, 2, Layers.LocomotionMask)) gap = Mathf.Min(gap, hit.distance + 0.1f);
            return gap;
        }

        SwimHand Swimmer(int i, Quaternion root, float dt)
        {
            var h = frame.Hands[i]; var local = h.Position; var v = (local - palmLocal[i]) / dt; bool known = palmLocal[i] != default; palmLocal[i] = local; if (!controls.Headset || !h.Tracked || !play.HasArm(i)) return default;
            var turn = root.ToNumerics(); return new SwimHand { Present = known, Position = body.Palm[i], Velocity = Num.Vector3.Transform(v, turn), Palm = Num.Vector3.Transform(-Num.Vector3.UnitY, turn * h.Rotation) };
        }

        void Water(in SwimCue c, Num.Vector3 head, float surface)
        {
            var at = new Num.Vector3(head.X, surface, head.Z);
            if (c.SplashIn > 0.6f) { bool big = c.SplashIn > 3; play.Sound(big ? "splash_big" : "splash_small", at, Math.Clamp(c.SplashIn / 5, 0.25f, 1)); fx.Play(big ? FxKind.SplashBig : FxKind.SplashSmall, at.ToUnity(), Vector3.up, Math.Clamp(c.SplashIn / 4, 0.4f, 1.6f)); play.Buzz(2, Math.Clamp(c.SplashIn / 6, 0.2f, 1), 0.15f); }
            if (c.Breach > 0.05f) { play.Sound("breach_out", at, 0.4f + c.Breach * 0.6f); fx.Play(FxKind.BreachColumn, at.ToUnity(), Vector3.up, 0.4f + c.Breach * 0.6f); play.Buzz(2, 0.4f + c.Breach * 0.6f, 0.2f); }
            for (int i = 0; i < 2; i++) { float s = i == 0 ? c.StrokeL : c.StrokeR; if (s > 0.1f) play.Rumble.Hum(i, s * 0.35f); if (s > 0.45f && play.Time > strokeAt[i]) { strokeAt[i] = play.Time + 0.55f; play.Sound("swim_stroke", body.Palm[i], s * 0.7f); } }
            if (swim.HeadUnder != headUnder) { headUnder = swim.HeadUnder; if (!headUnder) visor.Water(1); }
        }
        readonly float[] strokeAt = new float[2];

        // In a jaw, dying or dead the body goes where it is taken; the view never rolls.
        void Dragged(float dt)
        {
            turned = 0; var head = rig.Head.position.ToNumerics();
            if (diedAt < 0 && play.Me.GrabbedBy != 0 && play.World.Monsters.TryGetValue(play.Me.GrabbedBy, out var m))
            {
                var mouth = Num.Vector3.Zero; foreach (var p in MonsterTable.Get(m.Kind).Parts) if (p.Part == MonsterPart.MouthInside) mouth = p.Centre;
                var to = MonsterBody.ToWorld(m, null, mouth); rig.Root.position += ((to - head) * (1 - MathF.Exp(-dt * 14))).ToUnity(); return;
            }
            if (diedAt < 0) return;
            float t = play.Time - diedAt; if (t > Tuning.DyingSeconds - 0.5f) fadeTo = 1; views.StillInside &= Num.Vector3.Distance(rig.Head.position.ToNumerics(), play.Me.Pose.Head) < 0.34f;
            if (sinking) { Watch(t, dt, head); return; }
            // Dying ashore is watched from a few steps back and above.
            float share = Math.Clamp(t / 2, 0, 1), now = share * share * (3 - 2 * share); var back = Num.Vector3.Transform(new Num.Vector3(0, 1.4f, -2.2f), Rot.Yaw(controls.Headset ? BodyZones.Heading(rig.Head.rotation.ToNumerics()) : desktop.Yaw));
            rig.Root.position += (back * (now - outBack)).ToUnity(); outBack = now;
        }

        void Sink()
        {
            sinking = true; asDied = play.Me.Pose; sunkFrom = asDied.Head - Num.Vector3.UnitY * SimTuning.BodyBelowHead; sunkFloor = WorldGen.Height(sunkFrom.X, sunkFrom.Z) + Remains.OffFloor;
            sunkSurface = OceanWaves.Height(sunkFrom.X, sunkFrom.Z, play.Session.RenderTime, play.World.Storm01); deathHeading = controls.Headset ? BodyZones.Heading(rig.Head.rotation.ToNumerics()) : desktop.Yaw; eyeFrom = eyeWas = rig.Head.position.ToNumerics();
        }

        // In the sea you watch from just under the water, two steps behind your own body, while they tear at it. (From above, bloody water hides everything.)
        void Watch(float t, float dt, Num.Vector3 head)
        {
            var at = Remains.At(sunkFrom, sunkSurface, sunkFloor, t);
            // Nobody else tells you where your own body went: it sinks here by the same rule the server uses.
            if (play.Me.Life == LifeState.Dying) { var down = at - sunkFrom; var p = asDied; p.Head += down; p.HandL += down; p.HandR += down; play.Me.Pose = p; }
            var eye = at + Num.Vector3.Transform(new Num.Vector3(0, 0, -Remains.Behind), Rot.Yaw(deathHeading)); float sea = OceanWaves.Height(eye.X, eye.Z, play.Session.RenderTime, play.World.Storm01);
            eye.Y = MathF.Max(WorldGen.Height(eye.X, eye.Z) + 0.35f, MathF.Min(at.Y + 0.35f, sea - 0.4f));
            // Only the change is added, so that your own head stays yours to turn.
            float share = Math.Clamp(t / 0.9f, 0, 1), now = share * share * (3 - 2 * share); var want = Num.Vector3.Lerp(eyeFrom, eye, now); rig.Root.position += (want - eyeWas).ToUnity(); eyeWas = want; outBack = now;
            if (!controls.Headset) { float ease = 1 - MathF.Exp(-dt * 6); desktop.Yaw += MathF.IEEERemainder(deathHeading - desktop.Yaw, 2 * MathF.PI) * ease; desktop.Pitch += (MathF.Atan2(head.Y - at.Y, Remains.Behind) - desktop.Pitch) * ease; }
        }

        // ------------------------------------------------------------------ second half: hands, eyes and ears

        void LateUpdate()
        {
            if (controls == null) return;
            float dt = play.Dt; if (joined && play.Live && !rig.Frozen) Floor();
            Fill(dt); PlayerPose pose = default;
            if (play.Live)
            {
                play.Carried.Refresh(play.Session.Inventory, play.Session.LastProcessedCommand, play.World, play.Time);
                if (!controls.Headset) desktop.Pose(body, frame.Keys, play, boards, hands);
                hands.Step(body); if (joined) { pose = Pose(); if (play.Alive) play.Session.SetLocalPose(pose); }
                Slaps(); Lessons();
            }
            else steps.Card.Show = false;
            play.Cards.Tick(play.Time); boards.Step(body); Crew(); if (play.Live) BoardSurface.Hour = play.World.Hour; foreach (var f in faces) f.Show();
            if (!play.Live) { Finish(dt, 0); return; }
            double now = play.Session.RenderTime; views.Step(body, pose, now, dt); gore.Step(play.World, now, dt, play.Settings.Gore, rig.View.position, world, visor); world.Render(play.World, now, rig.Eye);
            SoundBank.ListenerUnderwater = body.HeadUnder || (diedAt >= 0 && sinking); visor.Under(SoundBank.ListenerUnderwater); ambience.Tick(play.World, play.Me, rig.View, now); mic.TalkHeld = controls.Headset ? frame.Hands[0].StickClick : frame.Keys.Talk; voices.Tick(play.Session, rig.View, body.HeadUnder);
            float danger = play.Alive ? play.Me.HuntMeter : 0, beat = ambience.HeartBeat; visor.SetDanger(danger, beat); if (danger > 0.35f && beat > 0.5f) play.Rumble.Hum(2, beat * danger * 0.45f);
            play.World.Rafts.TryGetValue(raft, out var on); bool held = hands.Left.Hanging || hands.Right.Hanging || (controls.Headset && (rig.Walker.IsHandTouching(true) || rig.Walker.IsHandTouching(false)));
            Finish(dt, blinkers.Step(controls.Headset ? play.Settings.Vignette : 0, on != null ? on.Velocity.Length() : 0, (body.Velocity - (on != null ? on.Velocity : default)).Length(), held, turned, diedAt >= 0 && outBack < 1 || play.Me.GrabbedBy != 0, dt));
        }

        // The first steps wait for calm: they are gone while something hunts, holds or eats you, and come back where they were.
        void Lessons()
        {
            var f = new LessonFacts { Time = play.Time, Alive = play.Alive && landed && diedAt < 0 && fade < 0.3f, Busy = play.Me.GrabbedBy != 0 || WristWatch.Hunted(play.Me), Head = body.Head, OnFoot = !body.Wet && body.Raft == 0, Raft = body.Raft, Inv = play.Inv, PackOpen = boards.PackOpen, GhostGood = hands.Ghost.Good, WithFriends = !boards.View.Solo, Online = boards.View.OnlineReady, Headset = controls.Headset };
            if (steps.Step(f)) Save(); if (steps.Ticked) { play.SoundHere("learn_recipe", 0.5f); play.Buzz(2, 0.45f, 0.09f); }
        }

        void Finish(float dt, float blinker)
        {
            InTheDark(dt); foreach (var c in play.Cues) if (c.InHead) SoundBank.PlayHere(c.Sound, c.Volume, c.Pitch); else SoundBank.Play(c.Sound, c.At.ToUnity(), c.Volume, c.Pitch); play.Cues.Clear();
            var buzz = play.Rumble.Step(dt); controls.Vibrate(0, buzz.X); controls.Vibrate(1, buzz.Y);
            fade = Mathf.MoveTowards(fade, fadeTo, dt * (fadeTo > fade ? 2.5f : 0.9f)); visor.SetComfortVignette(blinker); visor.SetFade(fade, Color.black);
        }

        // Plain darkness in a headset looks like a crash. After half a second of it something says what is going on; it hangs where you look, not on your nose.
        void InTheDark(float dt)
        {
            bool waiting = fade > 0.97f && (!play.Live || !landed); darkFor = waiting ? darkFor + Mathf.Min(Time.unscaledDeltaTime, 0.25f) : 0; bool show = darkFor > 0.5f;
            if (show)
            {
                float heading = BodyZones.Heading(rig.Head.rotation.ToNumerics()); if (!dark.Open) { darkHeading = heading; darkCard = new DarkCard(); }
                darkHeading += MathF.IEEERemainder(heading - darkHeading, 2 * MathF.PI) * (1 - MathF.Exp(-dt * 2.5f)); var ahead = new Num.Vector3(MathF.Sin(darkHeading), 0, MathF.Cos(darkHeading));
                dark.Position = rig.Head.position.ToNumerics() + ahead * 1.5f - Num.Vector3.UnitY * 0.04f; dark.Rotation = Rot.Look(ahead, Num.Vector3.UnitY); dark.Scale = 1.9f;
                darkCard.Doing = !string.IsNullOrEmpty(boards.View.Notice) && !play.Live ? boards.View.Notice : desk.Waiting; darkCard.Share = play.Live ? world.Progress : -1; darkCard.Draw(boards.Painter, dark.List, play.Time, darkFor);
            }
            dark.Open = show; darkFace.Show();
        }

        // Whatever goes wrong with colliders, nobody falls out of the world.
        void Floor()
        {
            var head = rig.Head.position; float ground = WorldGen.Height(head.x, head.z) + 0.14f; if (head.y >= ground) return;
            rig.Root.position += new Vector3(0, ground - head.y, 0); var v = rig.Body.linearVelocity; if (v.y < 0) rig.Body.linearVelocity = new Vector3(v.x, 0, v.z);
        }

        void Fill(float dt)
        {
            body.Head = rig.Head.position.ToNumerics(); body.HeadRotation = rig.Head.rotation.ToNumerics(); body.Heading = BodyZones.Heading(body.HeadRotation); body.Raft = raft; body.Wet = swim.Wet; body.HeadUnder = swim.HeadUnder;
            var carrier = play.Live && play.World.Rafts.TryGetValue(raft, out var on) ? on.Velocity + Num.Vector3.Cross(on.AngularVelocity, body.Head - on.Position) : default; body.Velocity = rig.Frozen ? default : controls.Headset ? rig.Walker.Velocity.ToNumerics() : rig.Body.linearVelocity.ToNumerics() + carrier;
            if (!controls.Headset) { carriedBy = raft; if (raft != 0 && play.World.Rafts.TryGetValue(raft, out var r)) { onRaft = r.ToLocal(body.Head); raftYaw = BodyZones.Heading(r.Rotation); } return; }
            for (int i = 0; i < 2; i++)
            {
                var follower = i == 0 ? rig.LeftFollower : rig.RightFollower; var hand = i == 0 ? rig.Left : rig.Right; var q = hand.rotation.ToNumerics(); var p = (rig.Frozen ? hand.position : follower.position).ToNumerics();
                body.Input[i] = frame.Hands[i]; body.Rotation[i] = q; body.Palm[i] = p; body.Tip[i] = p + Num.Vector3.Transform(new Num.Vector3(i == 0 ? 0.012f : -0.012f, -0.008f, 0.105f), q); body.Pinch[i] = p + Num.Vector3.Transform(new Num.Vector3(0, -0.03f, 0.055f), q);
            }
        }

        PlayerPose Pose()
        {
            var f = PoseFlags.None; if (controls.Headset && rig.Walker.IsHandTouching(true)) f |= PoseFlags.TouchLeft; if (controls.Headset && rig.Walker.IsHandTouching(false)) f |= PoseFlags.TouchRight; if (body.Wet) f |= PoseFlags.Swimming; if (body.HeadUnder) f |= PoseFlags.HeadUnderwater;
            if (boards.PackOpen) f |= PoseFlags.PackOpen; if (mic.Talking) f |= PoseFlags.Talking; if (!controls.Headset) f |= PoseFlags.Desktop;
            for (int i = 0; i < 2; i++) if (play.Inv.Hands[i].Id == ItemId.ConchShell && BodyZones.AtMouth(body.Palm[i], body.Head, body.HeadRotation)) f |= PoseFlags.ConchAtMouth;
            return new PlayerPose { Seq = ++poseSeq, FrameRaft = raft, Head = body.Head, HeadRot = body.HeadRotation, HandL = body.Palm[0], HandR = body.Palm[1], HandLRot = body.Rotation[0], HandRRot = body.Rotation[1], Velocity = body.Velocity, GripL = Byte(0), GripR = Byte(1), TriggerL = (byte)(Mathf.Clamp01(body.Input[0].Trigger) * 255), TriggerR = (byte)(Mathf.Clamp01(body.Input[1].Trigger) * 255), Flags = f };
        }
        byte Byte(int hand) => (byte)(hands[hand].Closed || !play.Inv.Hands[hand].IsEmpty || hands[hand].Fixed ? 255 : Mathf.Clamp01(body.Input[hand].Grip) * 255);

        // The sound and the feel of palms on whatever they land on, water included.
        void Slaps()
        {
            for (int i = 0; i < 2; i++)
            {
                var p = body.Palm[i]; var v = palmBefore[i] == default ? default : (p - palmBefore[i]) / play.Dt; palmBefore[i] = p; if (!controls.Headset || rig.Frozen) continue;
                bool now = rig.Walker.IsHandTouching(i == 0); float hit = Num.Vector3.Distance(v, default);
                if (now && !touching[i] && hit > 0.35f)
                {
                    var on = rig.Walker.HandSurface(i == 0); string sound = on != null ? "hand_slap_wood" : "hand_slap_sand"; if (on == null) switch (WorldGen.Surface(p.X, p.Z)) { case SurfaceKind.Grass: case SurfaceKind.JungleSoil: sound = "hand_slap_leaf"; break; case SurfaceKind.Rock: case SurfaceKind.Obsidian: case SurfaceKind.Reef: sound = "hand_slap_rock"; break; }
                    float loud = Math.Clamp(hit / 5, 0.15f, 1); play.Sound(sound, p, loud); play.Buzz(i, 0.15f + loud * 0.45f, 0.04f);
                }
                touching[i] = now; float depth = WorldGen.Depth(p.X, p.Z); bool wet = depth > 0 && p.Y < waves.Height(p.X, p.Z, OceanWaves.ShoreFactor(depth)); if (wet && !handWet[i] && v.Y < -1) { play.Sound("hand_slap_water", p, Math.Clamp(-v.Y / 5, 0.2f, 1)); fx.Play(FxKind.SplashSmall, p.ToUnity(), Vector3.up, 0.35f); play.Buzz(i, Math.Clamp(-v.Y / 6, 0.2f, 0.9f), 0.05f); } handWet[i] = wet;
            }
        }

        void Crew()
        {
            var v = boards.View; v.MicLevel = mic.Loudness; v.MicTrouble = mic.State == MicState.NoPermission ? "Microphone not allowed" : mic.State == MicState.NoDevice ? "No microphone found" : ""; v.Crew.Clear(); float real = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.5f); slow += (real - slow) * Mathf.Min(1, real * 1.5f); v.Fps = 1 / slow; if (!play.Live) return;
            if (landed && fade < 0.05f) pace.Step(Time.unscaledDeltaTime); v.Slowest = pace.Slowest; v.Jolts = pace.Jolts;
            foreach (var kv in play.World.Players) v.Crew.Add(new SessionView.Row { Id = kv.Key, Name = kv.Value.Name, Fur = kv.Value.FurColor, Loudness = kv.Key == play.Me.Id ? mic.Loudness : voices.Loudness(kv.Key), Muted = voices.IsMuted(kv.Key), Mine = kv.Key == play.Me.Id });
        }

        // ------------------------------------------------------------------ things that happened

        void Played(GameEvent e)
        {
            if (!play.Live) return;
            byte me = play.Me.Id; var w = play.World; EventAudio.Handle(e, w, me); gore.Handle(e, w); var at = e.P.ToUnity(); var way = e.V.ToUnity(); float far = Num.Vector3.Distance(e.P, body.Head);
            switch (e.Type)
            {
                case Core.EventType.Splash: if (e.B != me) fx.Play(e.F > 0.8f ? FxKind.SplashBig : FxKind.SplashSmall, at, Vector3.up, Mathf.Clamp(e.F, 0.3f, 3)); break;
                case Core.EventType.MonsterBreach: fx.Play(FxKind.BreachColumn, at, Vector3.up, 2); break;
                case Core.EventType.MonsterHit: if (w.Monsters.TryGetValue(e.A, out var m)) fx.Play(FxKind.HitFlash, MonsterBody.ToWorld(m, hands.TrailOf(m.Id), e.P).ToUnity(), -way, 0.5f + e.F / 40); break;
                case Core.EventType.NodeHit: { var kind = WorldGen.Nodes[e.A].Kind; fx.Play(kind == NodeKind.Boulder || kind == NodeKind.StonePile || kind == NodeKind.ObsidianVein || kind == NodeKind.ScrapHeap ? FxKind.StoneChips : kind == NodeKind.FiberBush || kind == NodeKind.GrapeBush ? FxKind.Leaves : FxKind.WoodChips, at, Vector3.up); break; }
                case Core.EventType.CellHit:
                    fx.Play(FxKind.WoodChips, at, Vector3.up); bool hard = false;
                    if (w.Monsters.TryGetValue(e.C, out var by)) { hard = by.Kind != MonsterKind.Ripjaw && by.Action == MonsterAction.RamRaft; fx.Play(!hard ? FxKind.SplashSmall : by.Kind == MonsterKind.Leviathan ? FxKind.BreachColumn : FxKind.SplashBig, at, Vector3.up, hard ? 1.2f : 1); }
                    if (e.A == raft) play.Buzz(2, hard ? 1 : 0.5f, hard ? 0.4f : 0.12f); break;
                case Core.EventType.CellDestroyed: case Core.EventType.StructureDestroyed: fx.Play(FxKind.WoodChips, at, Vector3.up, 2.5f); break;
                case Core.EventType.CellPlaced: if (e.C == (int)CellKind.LogFloat && far < 7 && (play.Inv.Hands[0].Id == ItemId.BuildersHammer || play.Inv.Hands[1].Id == ItemId.BuildersHammer)) { if (steps.Built()) Save(); } break;
                case Core.EventType.StructurePlaced: if (w.Structures.TryGetValue(e.A, out var s)) fx.Play(FxKind.SandPuff, w.WorldPosition(s).ToUnity(), Vector3.up); break;
                case Core.EventType.Explosion: fx.Play(e.C == 1 ? FxKind.ExplosionUnderwater : FxKind.Explosion, at, Vector3.up, Mathf.Max(0.5f, e.F / 4)); if (far < 25) play.Buzz(2, 1 - far / 30, 0.35f); break;
                case Core.EventType.TetherSnapped: fx.Play(FxKind.Sparks, at, Vector3.up, 0.5f); if (far < 3) play.Buzz(2, 0.8f, 0.1f); break;
                case Core.EventType.PlayerBitten: if (e.A == me) { visor.Blood(Mathf.Clamp01(0.3f + e.F / 40)); play.Buzz(2, 1, 0.35f); } break;
                case Core.EventType.PlayerGrabbed: if (e.A == me) { boards.CloseAll(); hands.Forget(); play.Buzz(2, 1, 0.5f); play.Tell(Card.Alarm("It has you!", controls.Headset ? "Shake both hands as hard as you can." : "Hit F and X until it lets go.")); } break;
                case Core.EventType.PlayerDied: if (e.A == me) Die(e.Cause, e.F, (e.C & GameEvent.Sea) != 0); break;
                case Core.EventType.CorpseBitten: if (e.A == me) { play.Buzz(2, e.C == 0 ? 0.7f : 1, e.C == 0 ? 0.12f : 0.3f); if (e.C != 0) visor.Blood(0.12f); } break;     // little before the eyes: there is something to see
                case Core.EventType.CorpseHeld: if (e.A == me) { play.Buzz(2, 0.8f, Remains.Stretch); visor.Blood(0.10f); } break;
                case Core.EventType.CorpseHalved: if (e.A == me) { play.Buzz(2, 1, 0.7f); visor.Blood(0.35f); } break;
                case Core.EventType.Swallowed: if (e.A == me) fade = fadeTo = 1; break;
                case Core.EventType.PlayerRespawned: if (e.A == me) Wake(e.P); break;
                case Core.EventType.CraftFinished: if (e.Audience == Audience.Only) { var r = RecipeTable.Get((ushort)e.A); if (r != null) { if (!steps.Teaches(r.Output)) play.Tell(Card.Made(r)); boards.Craft.Celebrate((ushort)e.A, play.Time); play.Buzz(2, 0.5f, 0.08f); fx.Play(FxKind.CraftPuff, ((body.Palm[0] + body.Palm[1]) / 2).ToUnity(), Vector3.up); } } break;
                case Core.EventType.RecipeLearned: { var r = RecipeTable.Get((ushort)e.A); if (r != null && !steps.On) play.Tell(Card.Learned(r)); break; } // ten of these in the first minute would bury the first steps; the craft page has them all
                case Core.EventType.CommandRejected: Rejected((CommandType)e.A, (RejectReason)e.B); break;
                case Core.EventType.BeaconLit: play.Tell(Card.Note("The beacon burns", "Every ship for a hundred miles can see it. You did it.", "icon_conch", 15, 0)); break;
                case Core.EventType.ServerNotice: play.Tell(Card.Note("Word goes round", e.Text ?? "")); break;
            }
        }

        // Misses in the heat of a fight are nobody's business; a refused plank deserves a reason.
        void Rejected(CommandType what, RejectReason why)
        {
            if (why == RejectReason.None || why == RejectReason.Cooldown || why == RejectReason.NotAlive || why == RejectReason.AlreadyTaken) return;
            bool fighting = what == CommandType.HitMonster || what == CommandType.HitNode || what == CommandType.Butcher || what == CommandType.PaddleStroke || what == CommandType.OpenContainer || what == CommandType.CloseContainer; if (fighting && why != RejectReason.WrongTool) return;
            play.Refuse(2, Card.Reason(why), what == CommandType.Craft || what == CommandType.CancelCraft || what == CommandType.SmashCraft ? "craft_fail" : "ui_error");
        }

        void Die(DeathCause why, float seconds, bool sea)
        {
            cause = why; lasted = seconds; diedAt = play.Time; outBack = 0; sinking = false; boards.CloseAll(); hands.Forget(); play.Buzz(2, 1, 0.6f);
            if (play.Settings.Gore == GoreLevel.Off) { fadeTo = 1; return; }
            views.FromOutside = views.StillInside = true;
            sinking = sea && why != DeathCause.Leviathan; if (sinking) Sink();
        }

        void Wake(Num.Vector3 at)
        {
            views.FromOutside = views.StillInside = false; diedAt = -1; sinking = false; rig.Freeze(true); Place(at, HeadingTo(at, boardAt)); fade = 1; fadeTo = 0; play.Carried.Forget(); play.Cards.Clear(); play.Tell(Card.Died(cause, lasted)); play.Buzz(2, 0.4f, 0.2f);
        }
    }
}
