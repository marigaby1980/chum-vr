using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    public enum UiKind : byte { Panel, Text, Icon, Bar, Ring, Model }
    public enum UiAlign : byte { Left, Centre, Right }
    public enum UiFont : byte { Body, Bold, Title }

    [Flags]
    public enum UiState : byte { None = 0, Hover = 1, Pressed = 2, Disabled = 4, Selected = 8, Pulse = 16 }

    /// <summary>
    /// One thing on a board. Boards are laid out in metres from the centre of the board, +X right, +Y up, so a panel is the
    /// same physical size in the headset and in a screenshot.
    /// </summary>
    public struct UiElement
    {
        public UiKind Kind;
        public UiState State;
        public float X, Y, W, H;
        public float Depth;             // metres in front of the board face
        public uint Color, ColorBottom; // 0xAARRGGBB vertical gradient; ColorBottom 0 = same as Color
        public float Radius;            // corner radius
        public float Border;
        public uint BorderColor;
        public float Glow;              // 0..1 soft halo in BorderColor
        public float Value;             // Bar and Ring fill, 0..1
        public string Text;             // Text content
        public float TextSize;          // cap height in metres; 0.012 is comfortable at arm's length
        public UiAlign Align;
        public UiFont Font;
        public bool Wrap;
        public string Icon;             // texture name without extension, e.g. "icon_weight"
        public ItemId Item;             // Kind Model: this item's 3D model, fitted into W x H
        public string ModelName;        // Kind Model: any other GLB, when Item is None
        public float Spin;              // Model: radians
        public int Action;              // non-zero = pokeable, handed back to the board that drew it
        public SlotRef Slot;            // non-empty = an inventory slot you can grab from or drop into
    }

    /// <summary>A board's contents for one frame. Rebuild it whenever something changes; the renderers diff it.</summary>
    public sealed class UiDrawList
    {
        public readonly List<UiElement> Elements = new List<UiElement>(256);
        public float Width, Height;     // metres
        public int Version;

        public void Begin(float width, float height) { Elements.Clear(); Width = width; Height = height; Version++; }
        public void Add(in UiElement e) => Elements.Add(e);
    }
}
