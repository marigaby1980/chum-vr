using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>One texture every shader can read. Files are paths below Resources/Chum without extension; more than one makes an array.</summary>
    public sealed class TextureSpec
    {
        public string Property;
        public string[] Files;
        public bool Srgb, Repeat = true, IsArray;
        /// <summary>What an array layer looks like while its file does not exist: RGBA bytes.</summary>
        public byte[] Missing = { 128, 128, 128, 255 };
    }

    /// <summary>A material as plain data: which shader, which textures, which numbers. Colours are linear.</summary>
    public sealed class MaterialSpec
    {
        public string Name, Shader;
        public int Queue = -1;                                      // -1: whatever the shader says
        public (string property, Vector4 value)[] Values = Array.Empty<(string, Vector4)>();
        public (string property, string file)[] Textures = Array.Empty<(string, string)>();
        public bool CastsShadows = true;
    }

    /// <summary>
    /// The one table of materials. Unity and the preview renderer both build theirs from it, so nothing can look right in a
    /// screenshot and wrong in the headset because somebody edited only one side.
    /// </summary>
    public static class Materials
    {
        public static readonly string[] PropLayers =
        {
            "L00_palm_bark", "L01_driftwood", "L02_wood_endgrain", "L03_plank", "L04_rope", "L05_rock", "L06_rock_mossy", "L07_obsidian",
            "L08_rusted_metal", "L09_forged_iron", "L10_bone", "L11_hide", "L12_cloth", "L13_leaf", "L14_flesh", "L15_coconut_husk",
        };
        public static readonly string[] TerrainLayers = { "sand", "wet_sand", "grass", "jungle_soil", "cliff", "reef" };   // ChumTerrain.hlsl counts on this order

        public static readonly TextureSpec[] Shared =
        {
            Array_("_PropA", "Textures/Props/", PropLayers, "_A", true, 128, 128, 128, 255), Array_("_PropN", "Textures/Props/", PropLayers, "_N", false, 128, 128, 255, 255), Array_("_PropM", "Textures/Props/", PropLayers, "_M", false, 0, 255, 128, 60),
            Array_("_TerrainA", "Textures/Terrain/", TerrainLayers, "_A", true, 128, 128, 128, 255), Array_("_TerrainN", "Textures/Terrain/", TerrainLayers, "_N", false, 128, 128, 255, 255), Array_("_TerrainM", "Textures/Terrain/", TerrainLayers, "_M", false, 0, 255, 128, 60),
            One("_ChumNoise", "Materials/Fx/noise"), One("_ChumRipples", "Materials/Fx/ripples"), One("_ChumCaustics", "Materials/Fx/caustics"), One("_ChumFoam", "Materials/Fx/foam"), One("_ChumSplats", "Materials/Fx/splats"), One("_ChumHide", "Materials/Fx/hide"), One("_ChumGrains", "Materials/Fx/grains_N"),
        };

        public static int CloudWidth(bool desktop) => desktop ? 4096 : 1536;
        public static int CloudHeight(bool desktop) => desktop ? 1024 : 512;
        public const int CloudNoiseSize = 64;                       // cubed, two bytes a texel, Materials/Fx/cloud_noise.bytes
        public const string CloudNoise = "Materials/Fx/cloud_noise", CloudShader = "Hidden/Chum/Clouds";

        static TextureSpec Array_(string property, string folder, string[] names, string suffix, bool srgb, byte r, byte g, byte b, byte a)
        {
            var files = new string[names.Length];
            for (int i = 0; i < files.Length; i++) files[i] = folder + names[i] + suffix;
            return new TextureSpec { Property = property, Files = files, Srgb = srgb, IsArray = true, Missing = new[] { r, g, b, a } };
        }

        static TextureSpec One(string property, string file) => new TextureSpec { Property = property, Files = new[] { file } };

        static (string, Vector4) V(string name, float x, float y = 0, float z = 0, float w = 0) => (name, new Vector4(x, y, z, w));

        public static readonly MaterialSpec[] All =
        {
            new MaterialSpec { Name = "Prop", Shader = "Chum/Prop" },
            new MaterialSpec { Name = "Leaf", Shader = "Chum/Leaf" },
            new MaterialSpec { Name = "Rope", Shader = "Chum/Prop", Values = new[] { V("_Surface", 0, 0, 0, 0) } },
            new MaterialSpec { Name = "Sail", Shader = "Chum/Leaf", Values = new[] { V("_Surface", 0, 1, 0, 0.45f) } },
            new MaterialSpec { Name = "Terrain", Shader = "Chum/Terrain" },
            new MaterialSpec { Name = "Ocean", Shader = "Chum/Ocean", CastsShadows = false },
            new MaterialSpec { Name = "Sky", Shader = "Chum/Sky", CastsShadows = false },
            new MaterialSpec { Name = "Gore", Shader = "Chum/Gore", Textures = Creature("gore_atlas"), Values = new[] { V("_Fur", 0.27f, 0.10f, 0.03f, 1) } },     // without the 1 every torn-off limb would be white
            new MaterialSpec { Name = "Guts", Shader = "Chum/Guts" },
            new MaterialSpec { Name = "Blood", Shader = "Chum/Blood" },
            new MaterialSpec { Name = "Splat", Shader = "Chum/Splat", CastsShadows = false },
            new MaterialSpec { Name = "Fx", Shader = "Chum/Fx", CastsShadows = false },
            new MaterialSpec { Name = "Ink", Shader = "Chum/Ink", CastsShadows = false },
            new MaterialSpec { Name = "Foam", Shader = "Chum/Foam", CastsShadows = false },
            new MaterialSpec { Name = "Motes", Shader = "Chum/Motes", CastsShadows = false },
            new MaterialSpec { Name = "Shafts", Shader = "Chum/Shafts", CastsShadows = false },
            new MaterialSpec { Name = "Rain", Shader = "Chum/Rain", CastsShadows = false },
            new MaterialSpec { Name = "Visor", Shader = "Chum/Visor", CastsShadows = false },
            new MaterialSpec { Name = "Ghost", Shader = "Chum/Ghost", CastsShadows = false },
            new MaterialSpec { Name = "Ui", Shader = "Chum/Ui", CastsShadows = false, Textures = new[] { ("_MainTex", "Textures/Ui/ui_atlas") } },
        };

        static (string, string)[] Creature(string set)
        {
            string at = "Textures/Creatures/" + set; var skin = new List<(string, string)> { ("_AlbedoTex", at + "_A"), ("_NormalTex", at + "_N"), ("_MaskTex", at + "_M") };
            if (set is "ripjaw" or "hookmaw" or "leviathan") skin.Add(("_GlowTex", at + "_E")); // only the monsters glow; for all others the shader falls back to black
            return skin.ToArray();
        }

        /// <summary>
        /// Every material that has to lie in the project: the table above, the clouds, whose shader is only ever asked for by name, one for each
        /// creature that has textures, and one more for the inside of each creature that can be cut up. What is missing here is missing in the game.
        /// </summary>
        public static List<MaterialSpec> Everything(IEnumerable<string> creatureSets)
        {
            var all = new List<MaterialSpec>(All) { new MaterialSpec { Name = "Clouds", Shader = CloudShader } };
            foreach (string set in creatureSets)
            {
                if (set == "gore_atlas") continue; all.Add(Find(char.ToUpperInvariant(set[0]) + set.Substring(1)));
                if (set is "ripjaw" or "hookmaw" or "leviathan") all.Add(Find("carcass_" + set));
            }
            return all;
        }

        /// <summary>
        /// The material a glTF file asks for by name. A name that is not in the table is a creature with its own texture set.
        /// </summary>
        public static MaterialSpec Find(string name)
        {
            foreach (var m in All) if (string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) return m;
            string set = name.ToLowerInvariant();
            // A monster under the knife keeps its own pictures (Tools/art/creatures/cuts.py).
            if (set.StartsWith("carcass_", StringComparison.Ordinal)) { set = set.Substring(8); return new MaterialSpec { Name = name, Shader = "Chum/Carcass", Textures = Creature(set), Values = new[] { set == "hookmaw" ? V("_Body", 1.05f, 16) : set == "leviathan" ? V("_Body", 1.5f, 14) : V("_Body", 0.28f, 10) } }; }
            return new MaterialSpec { Name = name, Shader = "Chum/Creature", Textures = Creature(set), Values = set == "ape" ? new[] { V("_Fur", 0.27f, 0.10f, 0.03f, 1) } : set == "hookmaw" ? new[] { V("_Body", 1.05f) } : set == "leviathan" ? new[] { V("_Body", 1.5f) } : Array.Empty<(string, Vector4)>() };
        }

        static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        /// <summary>0xAARRGGBB to linear light.</summary>
        public static Vector3 Linear(uint argb) => new Vector3(ToLinear(((argb >> 16) & 255) / 255f), ToLinear(((argb >> 8) & 255) / 255f), ToLinear((argb & 255) / 255f));

        // ------------------------------------------------------------------ picture settings, for URP's volume and for the preview

        /// <summary>Desktop only: bloom above this brightness, how strong, how wide; then exposure and vignette.</summary>
        public const float BloomThreshold = 1.3f, BloomIntensity = 0.24f, BloomScatter = 0.62f, Exposure = 1.0f, Vignette = 0.16f;

        // ------------------------------------------------------------------ what a creature's look means to its material

        /// <summary>Fills the material numbers of Chum/Creature: look, look2, wounds. wounds needs 8 entries, ages 8.</summary>
        public static void Creature(in CreatureLook look, System.Collections.Generic.List<Chum.Core.WoundMark> marks, double now, out Vector4 a, out Vector4 b, Vector4[] wounds, float[] ages)
        {
            int n = marks == null ? 0 : Math.Min(marks.Count, 8), first = marks == null ? 0 : marks.Count - n;
            a = new Vector4(look.EyeGlow, look.GlandGlow, look.Wetness, look.BloodCoat);
            b = new Vector4(look.Flush, look.Strip, (float)(now % 4096), n);
            for (int i = 0; i < 8; i++)
            {
                if (i >= n) { wounds[i] = Vector4.Zero; ages[i] = 0; continue; }
                var m = marks[first + i];
                wounds[i] = new Vector4(m.Position, m.Radius); ages[i] = MathF.Max(0, (float)(now - m.Bornf));
            }
        }
    }
}
