using System;
using System.Collections.Generic;
using Chum.Core;
using Chum.Net;
using Chum.Presentation;
using UnityEngine;

// Drawing, sound and voice as far as the game loop is concerned: they take what they are given and remember what matters to a test.
namespace Chum.Rendering
{
    public static class ModelLibrary { public static GameObject Prefab(string name) => new GameObject(name); public static GameObject Spawn(string name, Transform parent) { var g = new GameObject(name); g.transform.SetParent(parent, false); return g; } public static Mesh CollisionMesh(string name) => null; }
    public static class ChumMaterials { public static readonly Dictionary<string, float> Awake = new Dictionary<string, float>(); public static void Wake(GameObject model, float zeroToOne) => Awake[model.name] = zeroToOne; }
    public sealed class WorldView : MonoBehaviour { public static bool Built = true; public bool Ready => Built; public float Progress => Built ? 1 : 0.4f; public static WorldView Create(Transform p) => Make.A<WorldView>(p); public void Render(WorldState w, double now, Camera eye) { } public void SetBlood(BloodCloud[] c, int n) { } }
    public sealed class CreatureView : MonoBehaviour { public static CreatureView Create(string model, Transform p) => Make.A<CreatureView>(p); public SkeletonDef Skeleton { get; } = new SkeletonDef(); public Transform Bone(string n) => transform; public void Apply(ICreatureAnimator a, List<WoundMark> w, double now) { } public void SetApe(uint fur, LimbFlags lost, bool hide) { } }
    public sealed class GoreView : MonoBehaviour { public static GoreView Create(Transform p) => Make.A<GoreView>(p); }
    public enum FxKind { SplashSmall, SplashBig, BreachColumn, Bubbles, WoodChips, StoneChips, Leaves, Sparks, SandPuff, Smoke, Explosion, ExplosionUnderwater, Rain, FireFlame, CraftPuff, HitFlash }
    public sealed class FxView : MonoBehaviour { public readonly Chum.Presentation.ContactShade Shade = new Chum.Presentation.ContactShade(); public static readonly List<FxKind> Seen = new List<FxKind>(); public static FxView Create(Transform p) => Make.A<FxView>(p); public void Play(FxKind k, Vector3 at, Vector3 way, float size = 1) => Seen.Add(k); public GameObject Attach(FxKind k, Transform p, Vector3 at, float size = 1) { var g = new GameObject(k.ToString()); g.transform.SetParent(p, false); return g; } }
    public sealed class VisorView : MonoBehaviour { public static float Vignette, Fade; public static VisorView Create(Camera c) => Make.A<VisorView>(c.transform); public void Blood(float a) { } public void Under(bool water) { } public void Water(float a) { } public void SetDanger(float d, float b) { } public void SetComfortVignette(float v) => Vignette = v; public void SetFade(float f, Color c) => Fade = f; }
    public sealed class RopeView : MonoBehaviour { public static RopeView Create(Transform p) => Make.A<RopeView>(p); public void Set(Vector3 a, Vector3 b, float rest, float tension) { } }
    static class Make { public static T A<T>(Transform p) where T : Component { var g = new GameObject(typeof(T).Name); g.transform.SetParent(p, false); return g.AddComponent<T>(); } }
}
namespace Chum.Audio
{
    public static class SoundBank { public static readonly List<string> Heard = new List<string>(); public static float MasterVolume; public static bool ListenerUnderwater; public static void Play(string n, Vector3 at, float v = 1, float p = 1) => Heard.Add(n); public static void PlayHere(string n, float v = 1, float p = 1) => Heard.Add(n); public static AudioSource Loop(string n, Transform t, float v = 1, float far = 25) => null; }
    public sealed class Ambience : MonoBehaviour { public static Ambience Create(Transform p) { var g = new GameObject("Ambience"); g.transform.SetParent(p, false); return g.AddComponent<Ambience>(); } public float HeartBeat => 0; public void Tick(WorldState w, PlayerState me, Transform ears, double now) { } }
    public static class EventAudio { public static void Handle(GameEvent e, WorldState w, byte me) { } }
}
namespace Chum.Voice
{
    public sealed class VoiceHub : MonoBehaviour { public static VoiceHub Create(Transform p) { var g = new GameObject("Voices"); g.transform.SetParent(p, false); return g.AddComponent<VoiceHub>(); } public float Volume; public void Tick(IClientSession s, Transform ears, bool under) { } public float Loudness(byte p) => 0; readonly HashSet<byte> quiet = new HashSet<byte>(); public bool IsMuted(byte p) => quiet.Contains(p); public void SetMuted(byte p, bool on) { if (on) quiet.Add(p); else quiet.Remove(p); } }
    public enum MicState { Starting, Ready, NoPermission, NoDevice }
    public sealed class MicCapture : MonoBehaviour { public static MicCapture Create(Transform p) { var g = new GameObject("Mic"); g.transform.SetParent(p, false); return g.AddComponent<MicCapture>(); } public IClientSession Session; public bool Muted, PushToTalk, TalkHeld, Talking; public MicState State; public float Loudness; }
}
