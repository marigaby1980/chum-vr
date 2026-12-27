using System;
using System.Collections;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Mock;
using UnityEngine.XR.OpenXR.NativeTypes;
using UnityEngine.XR.OpenXR.TestTooling;

namespace Chum.Tests
{
    /// <summary>
    /// What each eye sees, through the pretended headset that Unity's OpenXR package brings along for tests. Everything is drawn once for both
    /// eyes, as on a Quest; a shader that gets that wrong looks perfect in every flat picture. The lenses look outwards like those of a Quest 3.
    /// </summary>
    public sealed class BothEyes : IDisposable
    {
        const int Width = 880; const float HalfWay = 0.0315f;
        readonly Camera eye; readonly RenderTexture[] paper = new RenderTexture[2]; MockOpenXREnvironment headset; XRDisplaySubsystem display; bool want; int got;

        /// <summary>Why there is no picture. Null while all is well.</summary>
        public string Trouble { get; private set; }

        public BothEyes(Camera eye)
        {
            this.eye = eye;
            try
            {
                headset = MockOpenXREnvironment.CreateEnvironment(); OpenXRSettings.Instance.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced; headset.Start();
                var loader = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null ? XRGeneralSettings.Instance.Manager.activeLoader : null; display = loader != null ? loader.GetLoadedSubsystem<XRDisplaySubsystem>() : null; if (display == null) Trouble = "the pretended headset has no display";
            }
            catch (Exception e) { Trouble = "the pretended headset did not start: " + e.Message; Debug.LogException(e); }
            RenderPipelineManager.endCameraRendering += Drawn;
        }

        void Drawn(ScriptableRenderContext context, Camera camera)
        {
            if (!want || camera != eye || display == null || display.GetRenderPassCount() == 0) return;
            var both = display.GetRenderTextureForRenderPass(0); if (both == null || both.dimension != TextureDimension.Tex2DArray || both.volumeDepth < 2) { Trouble = both == null ? "no picture to take" : "not one picture for both eyes: " + both.dimension + ", " + both.volumeDepth; return; }
            var orders = new CommandBuffer { name = "Both eyes" };
            for (int i = 0; i < 2; i++)
            {
                if (paper[i] == null) { paper[i] = new RenderTexture(new RenderTextureDescriptor(Width, Width * both.height / both.width, GraphicsFormat.R8G8B8A8_SRGB, 0)); paper[i].Create(); }
                orders.Blit(both, new RenderTargetIdentifier(paper[i]), i, 0);
            }
            context.ExecuteCommandBuffer(orders); context.Submit(); orders.Dispose(); got++;
        }

        /// <summary>Only once the session runs: before that the pretended headset has no views, and asking for them brings all of Unity down.</summary>
        static void Lenses()
        {
            MockRuntime.SetViewPose(XrViewConfigurationType.PrimaryStereo, 0, new Vector3(-HalfWay, 0, 0), Quaternion.identity, new Vector4(-0.94f, 0.72f, 0.77f, -0.87f));
            MockRuntime.SetViewPose(XrViewConfigurationType.PrimaryStereo, 1, new Vector3(HalfWay, 0, 0), Quaternion.identity, new Vector4(-0.72f, 0.94f, 0.77f, -0.87f));
        }

        /// <summary>Left and right eye side by side.</summary>
        public IEnumerator Photo(string name)
        {
            float started = Time.realtimeSinceStartup, until = started + 70; eye.ResetAspect(); eye.stereoTargetEye = StereoTargetEyeMask.Both; got = 0;
            while (Trouble == null && !(display.running && display.GetRenderPassCount() > 0) && Time.realtimeSinceStartup < until) yield return null;
            // The first frames are for the headset to settle. Nothing draws by itself on a machine without a window, so it is asked to.
            if (Trouble == null) { Lenses(); for (int i = 0; i < 4; i++) yield return null; }
            for (int i = 0; i < 4 && Trouble == null && Time.realtimeSinceStartup < until; i++)
            {
                yield return null; want = i >= 1; try { eye.Render(); } catch (Exception e) { Trouble = e.Message; Debug.LogException(e); }
                want = false; if (got >= 1) break;
            }
            if (got == 0) { Debug.Log($"##CHUMFACT {name}: no picture. {Trouble ?? "Nothing was drawn"}; running {display != null && display.running}, passes {(display != null ? display.GetRenderPassCount() : -1)}, stereo {eye.stereoEnabled}, session {MockRuntime.sessionState}"); Trouble ??= "nothing was drawn"; yield break; }

            int w = paper[0].width, h = paper[0].height; var picture = new Texture2D(w * 2, h, TextureFormat.RGB24, false); var active = RenderTexture.active;
            for (int i = 0; i < 2; i++) { RenderTexture.active = paper[i]; picture.ReadPixels(new Rect(0, 0, w, h), i * w, 0); }
            RenderTexture.active = active; picture.Apply(false); Photographer.Post(name, picture, $"both eyes, {w} x {h} each, {Time.realtimeSinceStartup - started:0.0} s"); UnityEngine.Object.Destroy(picture);
        }

        public void Dispose()
        {
            RenderPipelineManager.endCameraRendering -= Drawn; foreach (var p in paper) if (p != null) { p.Release(); UnityEngine.Object.Destroy(p); }
            try { headset?.Dispose(); } catch (Exception e) { Debug.LogException(e); }
            headset = null; display = null;
        }
    }
}
