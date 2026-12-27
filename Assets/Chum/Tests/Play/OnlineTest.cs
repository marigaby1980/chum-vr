using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Net;
using Chum.Relay;
using NUnit.Framework;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.TestTools;
using Num = System.Numerics;

namespace Chum.Tests
{
    /// <summary>
    /// A full crew of eight meets through Unity's real online service, with nothing but a room code. Everybody walks, two of them talk, and everybody has
    /// to see and hear it. A ninth is told that the room is full, and a seat that is given up can be taken again. Runs only where the environment
    /// variable CHUM_UNITY_PROJECT says which Unity project may be used for it.
    /// </summary>
    public sealed class OnlineTest
    {
        const int Packets = 100;
        static readonly string[] names = { "Ann", "Bob", "Cleo", "Dan", "Eve", "Finn", "Gus", "Hana" };

        readonly List<IClientSession> crew = new List<IClientSession>(); IClientSession extra; float began; float Clock => Time.realtimeSinceStartup - began;
        IClientSession Host => crew[0];
        static void Say(string what) => Debug.Log("##CHUMFACT online: " + what);

        [UnityTest, Timeout(300000)]
        public IEnumerator Eight_players_meet_with_a_room_code()
        {
            Belong(Environment.GetEnvironmentVariable("CHUM_UNITY_PROJECT")); if (!RelaySession.IsAvailable) Assert.Ignore("No Unity project is named, so there is no online service to ask.");
            LogAssert.ignoreFailingMessages = true; began = Time.realtimeSinceStartup; Assert.AreEqual(names.Length, Tuning.MaxPlayers);

            var making = RelaySession.HostAsync(new PlayerProfile { Name = names[0], FurColor = 0xE07A3C }, new WorldConfig { Seed = 7 }, new HostOptions { Log = line => Debug.Log("[online] " + line) }, false);
            yield return Wait(making); crew.Add(Result(making, "no room")); Assert.AreEqual(6, Host.JoinCode.Length, "A room code has six letters."); Say($"room open after {Clock:0.0} s");
            yield return Until(() => Host.Status == SessionStatus.InGame, 60); Assert.AreEqual(SessionStatus.InGame, Host.Status, "The host never got in: " + Host.StatusText);

            for (int i = 1; i < names.Length; i++) { yield return Join(names[i]); crew.Add(extra); extra = null; }
            yield return Until(() => crew.All(s => s.Status == SessionStatus.InGame && s.World.Players.Count == crew.Count) || crew.Any(s => s.Status == SessionStatus.Failed), 60);
            Say($"{crew.Count(s => s.Status == SessionStatus.InGame)} of {crew.Count} in the game after {Clock:0.0} s, they see {string.Join(" ", crew.Select(s => s.World.Players.Count))} players");
            foreach (var s in crew) { Assert.AreEqual(SessionStatus.InGame, s.Status, s.StatusText); Assert.AreEqual(crew.Count, s.World.Players.Count, "Somebody does not see everybody."); }

            // Everybody walks three metres, each their own way; Bob and Cleo say a hundred little packets each.
            var heard = new int[crew.Count]; byte bob = crew[1].LocalPlayerId, cleo = crew[2].LocalPlayerId;
            for (int i = 0; i < crew.Count; i++) { int who = i; byte self = crew[i].LocalPlayerId; crew[i].VoiceReceived += (speaker, sequence, opus, loudness) => { if (speaker != self && (speaker == bob || speaker == cleo)) heard[who]++; }; }
            var pose = crew.Select(s => s.LocalPlayer.Pose).ToArray(); var first = pose.ToArray(); var sound = new byte[60]; float from = Time.realtimeSinceStartup, next = from; int said = 0;
            while (said < Packets)
            {
                float t = Time.realtimeSinceStartup - from;
                for (int i = 0; i < crew.Count; i++)
                {
                    var step = new Num.Vector3(Mathf.Cos(i * 0.785f), 0, Mathf.Sin(i * 0.785f)) * Mathf.Min(3, t * 1.5f); pose[i].Seq++;
                    pose[i].Head = first[i].Head + step; pose[i].HandL = first[i].HandL + step; pose[i].HandR = first[i].HandR + step; crew[i].SetLocalPose(pose[i]);
                }
                while (said < Packets && Time.realtimeSinceStartup >= next) { next += 0.02f; said++; crew[1].SendVoice(sound, 0.5f); crew[2].SendVoice(sound, 0.5f); }
                Turn(); yield return null;
            }
            float Off() { float worst = 0; foreach (var s in crew) for (int i = 0; i < crew.Count; i++) worst = Mathf.Max(worst, Num.Vector3.Distance(s.World.Players[crew[i].LocalPlayerId].Pose.Head, pose[i].Head)); return worst; }
            yield return Until(() => Off() < 0.5f, 6); float off = Off();
            Say($"pings {string.Join(" ", crew.Select(s => s.PingMs))} ms; voice packets heard {string.Join(" ", heard)} (Bob and Cleo {Packets}, the others {2 * Packets}); nobody is seen further than {off:0.00} m from where they are");
            Assert.Less(off, 0.5f, "Somebody is not seen where they are."); for (int i = 0; i < crew.Count; i++) Assert.GreaterOrEqual(heard[i], (i == 1 || i == 2 ? 1 : 2) * Packets * 0.75f, names[i] + " misses too much of the voices.");

            // One too many.
            yield return Join("Ninth"); yield return Until(() => extra.Status == SessionStatus.Failed || extra.Status == SessionStatus.InGame, 30);
            Say($"a ninth is {extra.Status}: {extra.StatusText}"); Assert.AreEqual(SessionStatus.Failed, extra.Status); StringAssert.Contains("full", extra.StatusText); extra.Dispose(); extra = null;

            // Somebody goes home, somebody else takes the seat.
            var gone = crew[7]; byte id = gone.LocalPlayerId; crew.RemoveAt(7); gone.Dispose(); float left = Clock; yield return Until(() => !Host.World.Players.ContainsKey(id), 20); Say(Host.World.Players.ContainsKey(id) ? "the host still sees somebody who left" : $"the host sees somebody leave after {Clock - left:0.0} s");
            yield return Join("Ida"); crew.Add(extra); extra = null; yield return Until(() => crew[7].Status == SessionStatus.InGame && Host.World.Players.Count == crew.Count, 30);
            Say($"the free seat: {crew[7].Status}, {Host.World.Players.Count} players after {Clock:0.0} s"); Assert.AreEqual(SessionStatus.InGame, crew[7].Status, crew[7].StatusText);
        }

        /// <summary>Leaves the newcomer in extra. All eight share one guest account and one line, which the service may find a little hasty.</summary>
        IEnumerator Join(string name)
        {
            for (int again = 0; ; again++)
            {
                var coming = RelaySession.JoinAsync(new PlayerProfile { Name = name, FurColor = 0x808890 }, Host.JoinCode.ToLowerInvariant()); yield return Wait(coming);
                if (coming.Status == TaskStatus.RanToCompletion || again == 2) { extra = Result(coming, name + " finds no way in"); yield break; }
                Say(name + " tries again: " + coming.Exception?.InnerException?.Message); float end = Time.realtimeSinceStartup + 3; yield return Until(() => Time.realtimeSinceStartup > end, 4);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            extra?.Dispose(); extra = null; for (int i = crew.Count - 1; i >= 0; i--) crew[i].Dispose(); crew.Clear();
            if (UnityServices.State != ServicesInitializationState.Initialized || !AuthenticationService.Instance.IsSignedIn) yield break;
            yield return Wait(AuthenticationService.Instance.DeleteAccountAsync()); // nobody needs this guest again
        }

        void Turn() { foreach (var s in crew) s.Update(Time.unscaledDeltaTime); extra?.Update(Time.unscaledDeltaTime); }
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) { Turn(); yield return null; } }
        IEnumerator Wait(Task work) { float end = Time.realtimeSinceStartup + 60; while (!work.IsCompleted && Time.realtimeSinceStartup < end) { Turn(); yield return null; } }

        static T Result<T>(Task<T> work, string otherwise)
        {
            if (work.Status == TaskStatus.RanToCompletion) return work.Result;
            var why = work.Exception?.InnerException; string say = otherwise + ": " + (why == null ? "no answer within a minute" : why.Message + " " + why.InnerException?.Message); Say(say); Assert.Fail(say); return default;
        }

        static void Belong(string project)
        {
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(project) || !string.IsNullOrEmpty(Application.cloudProjectId)) return;
            var file = new UnityEditor.SerializedObject(UnityEditor.Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings")); file.FindProperty("cloudProjectId").stringValue = project; file.ApplyModifiedPropertiesWithoutUndo();
#endif
        }
    }
}
