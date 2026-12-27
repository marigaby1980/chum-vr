using System;
using System.Collections;
using System.IO;
using Chum.Core;
using Chum.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Chum.Tests
{
    /// <summary>Starts the real game on its real scene and plays a little. Any error or exception in the log fails the test by itself.</summary>
    public sealed class SoloGameTest
    {
        sealed class Script : IControls
        {
            public Keys Keys; public bool Headset => false;
#pragma warning disable 67
            public event Action<System.Numerics.Vector3, System.Numerics.Quaternion> HeadMoved;
#pragma warning restore 67
            public void Read(ControlFrame f) { f.HeadTracked = true; f.Keys = Keys; f.Typed = ""; }
            public void Vibrate(int hand, float strength) { }
            public void Close() { }
        }

        // The player's own island is not a place for tests.
        [SetUp] public void SetUp() { Boot.Folder = Path.Combine(Application.temporaryCachePath, "chum-test"); if (Directory.Exists(Boot.Folder)) Directory.Delete(Boot.Folder, true); Directory.CreateDirectory(Boot.Folder); }
        [TearDown] public void TearDown() { Boot.Devices = null; Boot.Folder = null; }

        [UnityTest, Timeout(180000)]
        public IEnumerator A_solo_game_starts_and_plays()
        {
            var script = new Script(); Boot.Devices = () => script; yield return SceneManager.LoadSceneAsync("Main");
            float until = Time.realtimeSinceStartup + 60; while (Boot.Trouble == null && (Boot.Game == null || !Boot.Game.Player.Alive) && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsNull(Boot.Trouble); Assert.IsNotNull(Boot.Game, "The game did not start."); Assert.IsTrue(Boot.Game.Player.Alive, "The game started but never put the player into the world.");
            // The island is built on worker threads, which takes a while on a small machine. Until it stands the picture stays dark.
            until = Time.realtimeSinceStartup + 45; while (Boot.Game.Fade > 0.01f && Time.realtimeSinceStartup < until) yield return null; Assert.AreEqual(0, Boot.Game.Fade, 0.01f, "The picture is still dark after 45 seconds.");
            yield return new WaitForSeconds(1); var from = Boot.Game.Body.Head;
            script.Keys.Move = new System.Numerics.Vector2(0, 1); yield return new WaitForSeconds(1.5f); script.Keys.Move = default; Assert.Greater((Boot.Game.Body.Head - from).Length(), 1, "Walking does not move the player.");
            script.Keys.Pack = true; yield return new WaitForSeconds(0.2f); script.Keys.Pack = false; yield return new WaitForSeconds(1); Assert.IsTrue(Boot.Game.Boards.PackOpen, "The pack does not open.");
            script.Keys.Craft = true; yield return new WaitForSeconds(0.2f); script.Keys.Craft = false; yield return new WaitForSeconds(2); Assert.AreEqual(LifeState.Alive, Boot.Game.Player.Me.Life);
        }
    }
}
