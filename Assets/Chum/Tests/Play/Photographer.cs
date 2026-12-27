using System;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Chum.Tests
{
    /// <summary>
    /// Takes the picture at the very end of a frame, when everything has its place. Free, the camera leaves the player's head for a view from
    /// outside. The pictures go into the log as text, because the log is the one thing a build in the cloud always hands back.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class Photographer : MonoBehaviour
    {
        const int Width = 1200, Height = 750, Line = 3000;
        public Camera Eye; public bool Free; public Vector3 At, To; public float View = 80; public string Want; public int Taken;

        void Update()
        {
            if (Eye == null) return;
            if (Free) Eye.transform.SetPositionAndRotation(At, Quaternion.LookRotation(To - At));
            Eye.fieldOfView = View; Eye.aspect = (float)Width / Height;
        }

        void LateUpdate()
        {
            if (Want == null || Eye == null) return;
            string name = Want; try { Shoot(name); } catch (Exception e) { Debug.LogException(e); }
            Want = null;
        }

        /// <summary>Writes a picture into the log.</summary>
        public static void Post(string name, Texture2D picture, string facts)
        {
            // Unity paints whatever it cannot shade in one loud pink.
            var pixels = picture.GetPixels32(); int pink = 0; double light = 0; foreach (var p in pixels) { if (p.r > 240 && p.g < 16 && p.b > 240) pink++; light += p.r + p.g + p.b; }
            var text = Convert.ToBase64String(picture.EncodeToJPG(85)); int parts = (text.Length + Line - 1) / Line;
            for (int i = 0; i < parts; i++) Debug.Log("##CHUMPIC " + name + " " + i + " " + parts + " " + text.Substring(i * Line, Math.Min(Line, text.Length - i * Line)));
            Debug.Log($"##CHUMFACT {name}: light {light / pixels.Length / 765:0.00}, pink {100.0 * pink / pixels.Length:0.00} %, {facts}");
        }

        void Shoot(string name)
        {
            float started = Time.realtimeSinceStartup; int mask = Eye.cullingMask; if (Free) Eye.cullingMask = ~0;
            var paper = new RenderTexture(new RenderTextureDescriptor(Width, Height, GraphicsFormat.R8G8B8A8_SRGB, 24) { msaaSamples = 4 }); paper.Create();
            var before = Eye.targetTexture; Eye.targetTexture = paper; Eye.Render(); Eye.targetTexture = before; Eye.cullingMask = mask;
            var active = RenderTexture.active; RenderTexture.active = paper; var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false); picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); picture.Apply(false); RenderTexture.active = active;
            Post(name, picture, $"{ChumGraphics.Tier}, eye {Eye.transform.position}, {Time.realtimeSinceStartup - started:0.0} s to draw");
            Destroy(picture); paper.Release(); Destroy(paper); Taken++;
        }
    }
}
