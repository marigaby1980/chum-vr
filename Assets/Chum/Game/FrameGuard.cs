using System;
using System.Collections.Generic;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features.Extensions.PerformanceSettings;

namespace Chum.Game
{
    /// <summary>Keeps a headset without a PC on its own pace: asks for steady speed, saves work where the lens blurs anyway, and softens the picture before it comes late.</summary>
    public sealed class FrameGuard : MonoBehaviour
    {
        // How sharp, how much is saved towards the edge of the lens, how far shadows reach.
        static readonly (float Sharp, float Edge, float Shadows)[] levels = { (1.00f, 0.4f, 40), (0.90f, 0.7f, 40), (0.80f, 1.0f, 26), (0.68f, 1.0f, 14) };
        const string Remembered = "chum.sharpness";
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>(); readonly FrameTiming[] timing = new FrameTiming[1]; XRDisplaySubsystem display; FrameBudget budget; SessionView view;

        /// <summary>view: the board that tells testers how it is going.</summary>
        public static void Create(Transform parent, SessionView view) { if (!Application.isMobilePlatform || Application.isEditor) return; var g = new GameObject("Frame guard").AddComponent<FrameGuard>(); g.view = view; g.transform.SetParent(parent, false); }

        void Update()
        {
            if (budget == null && !Begin()) return;
            FrameTimingManager.CaptureFrameTimings(); float chip = FrameTimingManager.GetLatestTimings(1, timing) > 0 ? (float)(timing[0].gpuFrameTime / 1000) : 0;
            if (budget.Step(Time.unscaledDeltaTime, chip)) { Use(); PlayerPrefs.SetInt(Remembered, budget.Level); }
        }

        /// <summary>A Quest 2 has less than half the graphics power of a Quest 3 or 3S, so it starts one step softer and works its way up if it can.</summary>
        static bool Weak => SystemInfo.deviceModel.Contains("Quest 2");

        bool Begin()
        {
            SubsystemManager.GetSubsystems(displays); foreach (var d in displays) if (d.running) display = d; if (display == null) return false;
            if (!display.TryGetDisplayRefreshRate(out float rate) || rate < 50) rate = 72;
            foreach (var domain in new[] { PerformanceDomain.Cpu, PerformanceDomain.Gpu }) try { XrPerformanceSettingsFeature.SetPerformanceLevelHint(domain, PerformanceLevelHint.SustainedHigh); } catch (Exception e) { Debug.LogWarning("This headset takes no wishes about its speed: " + e.Message); }
            view.FpsWanted = rate; budget = new FrameBudget(1 / rate, PlayerPrefs.GetInt(Remembered, Weak ? 1 : 0)); Use(); return true;
        }

        void Use()
        {
            var l = levels[budget.Level]; view.Sharpness = l.Sharp; ChumGraphics.Soften(l.Sharp, l.Shadows);
            display.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None; display.foveatedRenderingLevel = l.Edge;
        }
    }
}
