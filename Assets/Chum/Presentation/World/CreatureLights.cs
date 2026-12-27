using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What a living monster adds to the light: a Hookmaw's lure, a Leviathan's burning gill sacs. Offer them before WorldLook.Update.</summary>
    public static class CreatureLights
    {
        public static void Add(SceneLights lights, MonsterState m, IMonsterAnimator body, double now)
        {
            if (m.Action == MonsterAction.Carcass) return;
            float glow = body.Look.GlandGlow; if (glow < 0.02f) return;
            if (m.Kind == MonsterKind.Hookmaw && !m.HasLost(MonsterPart.Lure)) lights.Add(body.PartPosition(MonsterPart.Lure), new Vector3(0.18f, 1.0f, 0.82f) * (2.4f * glow), 9 * m.Scale);
            else if (m.Kind == MonsterKind.Leviathan) lights.Add(body.PartPosition(MonsterPart.Gills), new Vector3(1.0f, 0.34f, 0.08f) * (14 * glow * SceneLights.Flicker(now, m.Id)), 22 * m.Scale);
        }
    }
}
