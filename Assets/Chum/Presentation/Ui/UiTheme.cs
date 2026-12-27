using System;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>Colours (0xAARRGGBB, from the art bible) and the few sizes every board shares.</summary>
    public static class UiTheme
    {
        // Boards are read in full sun with something swimming towards you. Wells (pockets, keys, tracks) are a mid slate blue, so that dark
        // things such as berries and iron stand out in them; rims are 3:1 against whatever they lie on, lettering 4.5:1. BoardTests measures it.
        public const uint Slate = 0xFF142733, SlateTop = 0xFF1B3443, SlateDeep = 0xFF0D1B24;
        public const uint Slot = 0xFF34566B, SlotTop = 0xFF2B485A, SlotLit = 0xFF3F7186, SlotRim = 0xFF8FB0C1, Edge = 0xFF67899B;
        public const uint Frame = 0xFF7B5B3E, FrameLight = 0xFFA98B62, FrameDark = 0xFF4A3524;
        public const uint Teal = 0xFF35D0BA, TealDark = 0xFF16776F;
        public const uint Coral = 0xFFFF5A4E, CoralDark = 0xFF9A2B26;
        public const uint Gold = 0xFFF2B84B, GoldDark = 0xFF9A6A1E;
        public const uint Bone = 0xFFF3EBDD, Muted = 0xFFA6BCC2, Faint = 0xFF8CA5AE, Ink = 0xFF0B171E;
        public const uint Water = 0xFF59B7F0;

        // Cap heights in metres. Nothing a player has to read is smaller than Small.
        public const float Small = 0.009f, Body = 0.0100f, Strong = 0.012f, Heading = 0.0155f;

        public static uint Alpha(uint c, float a) => (c & 0x00FFFFFF) | (uint)(Math.Clamp(a, 0, 1) * 255 + 0.5f) << 24;

        /// <summary>Blend in sRGB, which is what "a bit lighter" means to an eye.</summary>
        public static uint Mix(uint a, uint b, float t)
        {
            t = Math.Clamp(t, 0, 1);
            uint r = 0;
            for (int s = 0; s < 32; s += 8) { float x = (a >> s) & 255, y = (b >> s) & 255; r |= (uint)(x + (y - x) * t + 0.5f) << s; }
            return r;
        }
        public static uint Lighter(uint c, float t) => (c & 0xFF000000) | (Mix(c, 0xFFFFFFFF, t) & 0x00FFFFFF);
        public static uint Darker(uint c, float t) => (c & 0xFF000000) | (Mix(c, 0xFF000000, t) & 0x00FFFFFF);

        /// <summary>Dark or light lettering, whichever reads better on this colour.</summary>
        public static uint On(uint background)
        {
            float r = (background >> 16) & 255, g = (background >> 8) & 255, b = background & 255;
            return 0.299f * r + 0.587f * g + 0.114f * b > 130 ? Ink : Bone;
        }

        public static uint Wear(float left01) => left01 > 0.5f ? Teal : left01 > 0.22f ? Gold : Coral;

        public static uint Tier(int tier) => tier <= 0 ? Muted : tier == 1 ? Teal : tier == 2 ? Gold : Coral;

        public static string IconOf(RecipeCategory c)
        {
            switch (c)
            {
                case RecipeCategory.Tools: return "icon_tools";
                case RecipeCategory.Weapons: return "icon_weapons";
                case RecipeCategory.Survival: return "icon_survival";
                case RecipeCategory.Materials: return "icon_materials";
                default: return "icon_gear";
            }
        }

        public static string IconOf(Station s)
        {
            switch (s)
            {
                case Station.Campfire: return "icon_station_campfire";
                case Station.Workbench: return "icon_station_workbench";
                case Station.Forge: return "icon_station_forge";
                default: return "icon_hand";
            }
        }

        public static string NameOf(Station s)
        {
            switch (s)
            {
                case Station.Campfire: return "Campfire";
                case Station.Workbench: return "Workbench";
                case Station.Forge: return "Forge";
                default: return "Bare hands";
            }
        }
    }
}
