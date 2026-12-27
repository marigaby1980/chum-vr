using System;
using System.Collections;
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
    /// Two players meet through Unity's real online service, with nothing but a room code, then one walks and talks and the other has to see
    /// and hear it. Runs only where the environment variable CHUM_UNITY_PROJECT says which Unity project may be used for it.
    /// </summary>
    public sealed class OnlineTest
    {
        IClientSession ann, bob; float began; float Clock => Time.realtimeSinceStartup - began;
        static void Say(string what) => Debug.Log("##CHUMFACT online: " + what);

        [UnityTest, Timeout(240000)]
        public IEnumerator Two_players_meet_with_a_room_code()
        {
            Belong(Environment.GetEnvironmentVariable("CHUM_UNITY_PROJECT")); if (!RelaySession.IsAvailable) Assert.Ignore("No Unity project is named, so there is no online service to ask.");
            LogAssert.ignoreFailingMessages = true; began = Time.realtimeSinceStartup;

            var making = RelaySession.HostAsync(new PlayerProfile { Name = "Ann", FurColor = 0xE07A3C }, new WorldConfig { Seed = 7 }, new HostOptions { Log = line => Debug.Log("[online] " + line) }, false);
            yield return Wait(making); ann = Result(making, "no room"); Assert.AreEqual(6, ann.JoinCode.Length, "A room code has six letters."); Say($"room open after {Clock:0.0} s");
            yield return Until(() => ann.Status == SessionStatus.InGame, 60); Assert.AreEqual(SessionStatus.InGame, ann.Status, "The host never got in: " + ann.StatusText);

            var coming = RelaySession.JoinAsync(new PlayerProfile { Name = "Bob", FurColor = 0x808890 }, ann.JoinCode.ToLowerInvariant());
            yield return Wait(coming); bob = Result(coming, "no way in");
            yield return Until(() => bob.Status == SessionStatus.InGame && ann.World.Players.Count == 2 && bob.World.Players.Count == 2 || bob.Status == SessionStatus.Failed, 60);
            Say($"guest is {bob.Status} after {Clock:0.0} s, {bob.StatusText}"); Assert.AreEqual(SessionStatus.InGame, bob.Status, bob.StatusText); Assert.AreEqual(2, ann.World.Players.Count); Assert.AreEqual(2, bob.World.Players.Count);

            // Bob walks three metres and says a hundred little packets.
            int heard = 0; ann.VoiceReceived += (speaker, sequence, opus, loudness) => { if (speaker == bob.LocalPlayerId) heard++; };
            var pose = bob.LocalPlayer.Pose; var first = pose; var sound = new byte[60]; float from = Time.realtimeSinceStartup, next = from; int said = 0;
            while (said < 100)
            {
                float t = Time.realtimeSinceStartup - from; var step = new Num.Vector3(Mathf.Min(3, t * 1.5f), 0, 0); pose.Seq++; pose.Head = first.Head + step; pose.HandL = first.HandL + step; pose.HandR = first.HandR + step; bob.SetLocalPose(pose);
                while (said < 100 && Time.realtimeSinceStartup >= next) { next += 0.02f; said++; bob.SendVoice(sound, 0.5f); }
                Turn(); yield return null;
            }
            yield return Until(() => Num.Vector3.Distance(ann.World.Players[bob.LocalPlayerId].Pose.Head, pose.Head) < 0.5f && heard >= 95, 5);
            float off = Num.Vector3.Distance(ann.World.Players[bob.LocalPlayerId].Pose.Head, pose.Head);
            Say($"ping {bob.PingMs} ms, {heard} of {said} voice packets heard, the host sees the guest {off:0.00} m from where it is"); Assert.Less(off, 0.5f, "The host does not see the guest walk."); Assert.GreaterOrEqual(heard, 80, "Too much of the voice got lost.");

            int guest = bob.LocalPlayerId; bob.Dispose(); bob = null; yield return Until(() => !ann.World.Players.ContainsKey((byte)guest), 20); Say(ann.World.Players.Count == 1 ? "the host sees the guest leave" : "the host still sees a guest who left");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            bob?.Dispose(); ann?.Dispose(); bob = ann = null; if (UnityServices.State != ServicesInitializationState.Initialized || !AuthenticationService.Instance.IsSignedIn) yield break;
            yield return Wait(AuthenticationService.Instance.DeleteAccountAsync()); // nobody needs this guest again
        }

        void Turn() { ann?.Update(Time.unscaledDeltaTime); bob?.Update(Time.unscaledDeltaTime); }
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
