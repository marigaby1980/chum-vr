using System;
using Chum.Core;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;

namespace Chum.Game
{
    /// <summary>Hooks the gore simulation to the session, the picture and the player's gore setting.</summary>
    public sealed class GoreStage
    {
        readonly GoreView view; readonly Func<MonsterState, System.Numerics.Vector3, System.Numerics.Vector3> onBody; GoreWorld ground; GoreSim sim; GoreLevel level;

        public GoreStage(Transform parent, Func<MonsterState, System.Numerics.Vector3, System.Numerics.Vector3> onBody) { view = GoreView.Create(parent); this.onBody = onBody; }

        static GoreSettings For(GoreLevel level) { var s = Application.isMobilePlatform ? GoreSettings.Quest : GoreSettings.Overkill; s.Amount = level == GoreLevel.Overkill ? 1 : level == GoreLevel.Reduced ? 0.35f : 0; return s; }

        GoreSim Ready(WorldState world)
        {
            if (sim == null) { ground = new GoreWorld(world); sim = new GoreSim(For(level), ground) { PlaceOnBody = onBody }; } else if (ground.State != world) { ground.State = world; sim.Clear(); }
            return sim;
        }

        public void Forget() => sim?.Clear();
        public void Handle(in GameEvent e, WorldState world) => Ready(world).Handle(e, world);

        public void Step(WorldState world, double now, float dt, GoreLevel wanted, Vector3 eye, WorldView water, VisorView visor)
        {
            var s = Ready(world); if (wanted != level) { level = wanted; s.Settings = For(level); s.Clear(); }
            ground.Time = now; s.Eye = eye.ToNumerics(); s.Update(world, now, dt); view.Draw(s); water.SetBlood(s.Clouds, s.CloudCount);
            if (s.OnLens > 0) { visor.Blood(Mathf.Clamp01(s.OnLens)); s.OnLens = 0; }
        }
    }

    static class GoreDrawing
    {
        /// <summary>For a GoreView that cannot draw yet. A Draw of its own always wins over this one, so nothing needs changing here on the day it gets one.</summary>
        public static void Draw(this GoreView view, GoreSim sim) { }
    }
}
