using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What a living monster adds to the light: a Hookmaw's lure, a Leviathan's burning gill sacs. Offer them before WorldLook.Update.</summary>
    public static class CreatureLights
    {
        public static void Add(SceneLights lights, MonsterKind kind, float scale, int seed, IMonsterAnimator body, double now)
        {
            float glow = body.Look.GlandGlow; if (glow < 0.02f) return;      // nothing glows on the dead, or without its lure
            if (kind == MonsterKind.Hookmaw) lights.Add(body.PartPosition(MonsterPart.Lure), new Vector3(0.18f, 1.0f, 0.82f) * (2.4f * glow), 9 * scale);
            else if (kind == MonsterKind.Leviathan) lights.Add(body.PartPosition(MonsterPart.Gills), new Vector3(1.0f, 0.34f, 0.08f) * (14 * glow * SceneLights.Flicker(now, seed)), 22 * scale);
        }
    }

    /// <summary>Which extra pieces a mauled body shows.</summary>
    public static class CreatureParts
    {
        public const string Stumps = "ape_stumps";

        /// <summary>The nodes of ape_stumps, by the limb that has to be gone.</summary>
        public static bool Shows(string stump, LimbFlags lost)
        {
            var limb = stump == "stump_arm_l" ? LimbFlags.ArmLeft : stump == "stump_arm_r" ? LimbFlags.ArmRight : stump == "stump_leg_l" ? LimbFlags.LegLeft : stump == "stump_leg_r" ? LimbFlags.LegRight
                : stump == "stump_neck" ? LimbFlags.Head : stump == "stump_torso" ? LimbFlags.Torn : LimbFlags.None;
            return (lost & limb) != 0;
        }

        /// <summary>A carcass that has been cut up completely is only ribs.</summary>
        public static bool OnlyRibs(in CreatureLook look) => look.Strip > 0.99f;
        public static string Ribs(string model) => "carcass_ribs_" + model;

        /// <summary>From death until only ribs are left another model lies there: same bones, but it sags and has real openings. One node per butcher stage.</summary>
        public static bool IsCarcass(in CreatureLook look) => look.Strip > 0.01f && !OnlyRibs(look);
        public static string Carcass(string model) => "carcass_cut_" + model;
        static readonly string[] stages = { "cut0", "cut1", "cut2", "cut3" };
        public static int Stage(in CreatureLook look) => System.Math.Clamp((int)(look.Strip * 4 + 0.05f), 0, 3);
        public static bool ShowsCut(string node, int stage) => Is(node, "rest") || Is(node, stages[stage]);
        static bool Is(string node, string piece) => node.StartsWith(piece, System.StringComparison.Ordinal) && (node.Length == piece.Length || string.CompareOrdinal(node, piece.Length, "_LOD", 0, 4) == 0);
    }
}
