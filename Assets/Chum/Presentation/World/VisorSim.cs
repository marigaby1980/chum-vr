using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// What is right before the eyes. In the air blood sticks there: drops and splashes that run and dry. Under water nothing sticks; the same
    /// blood is a red haze that comes in from the rim and that the sea carries off. Positions are in view units, -1..1 across the picture, so
    /// it needs no camera.
    /// </summary>
    public sealed class VisorSim
    {
        const int Bead = 2, Splash = 3, Wisp = 4, Haze = 5;     // as in Chum/Visor
        struct Drop { public Vector2 At; public float Size, Age, Life, Run; public int Kind; }
        readonly Drop[] drops = new Drop[40]; int count; uint seed = 77;
        float danger, beat, tunnel, fade, pulse, haze, clock; bool under; Vector3 fadeColor;
        public readonly MeshData Mesh = new MeshData(48 * 4, 48 * 6, false, true, 2);

        float R() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFFFF) / 16777216f; }

        /// <summary>A little is a few drops. A lot comes with splashes as big as a fist, at the rim: the middle of the view must stay usable.</summary>
        public void Blood(float amount)
        {
            amount = Math.Clamp(amount, 0, 1);
            if (under)
            {
                haze = MathF.Min(0.8f, haze + 0.45f * amount);
                for (int i = 0, n = 1 + (int)(amount * 4); i < n; i++) { float a = R() * 6.2832f; Add(new Drop { At = new Vector2(MathF.Cos(a), MathF.Sin(a)) * (0.72f + 0.38f * R()), Size = 0.30f + 0.34f * R(), Life = 1.8f + 1.8f * R(), Run = R(), Kind = Wisp }); }
                return;
            }
            int small = (int)MathF.Ceiling(amount * 14), big = amount > 0.4f ? 1 + (int)((amount - 0.4f) * 4) : 0;
            for (int i = 0; i < small + big; i++)
            {
                bool splash = i < big; float a = R() * 6.2832f, r = splash ? 0.80f + 0.25f * R() : 0.45f + 0.55f * MathF.Sqrt(R());
                Add(new Drop { At = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, Size = splash ? 0.20f + 0.16f * R() : 0.035f * (0.5f + 1.6f * R() * R()), Life = splash ? 4 + 3 * R() : 3 + 4 * R(), Run = R(), Kind = splash ? Splash : Bead });
            }
        }

        void Add(in Drop d) { int k = count < drops.Length ? count++ : (int)(R() * (drops.Length - 1)); drops[k] = d; }

        /// <summary>Whether the eyes are under water. Set it every frame.</summary>
        public void Under(bool yes) => under = yes;
        /// <summary>Rinses blood off. It leaves no drops of its own: there is no lens in front of an eye for them to sit on.</summary>
        public void Water(float amount) { if (amount > 0.6f) for (int i = 0; i < count; i++) drops[i].Age += 1.5f; }
        public void Danger(float level, float heartbeat) { danger = level; beat = heartbeat; }
        public void Tunnel(float level) => tunnel = level;
        public void Fade(float level, Vector3 linearColor) { fade = level; fadeColor = linearColor; }

        /// <summary>False when there is nothing to draw.</summary>
        public bool Step(float dt)
        {
            pulse += (danger * (0.55f + 0.45f * beat) - pulse) * MathF.Min(1, dt * 12);
            haze *= MathF.Exp(-dt * (under ? 0.9f : 3)); clock = (clock + dt) % 1000;
            for (int i = 0; i < count; i++)
            {
                ref var d = ref drops[i]; d.Age += dt * (d.Kind == Wisp == under ? 1 : 4); if (d.Age >= d.Life) { drops[i--] = drops[--count]; continue; }
                if (d.Kind == Wisp) { d.At *= 1 + 0.10f * dt; d.Size += 0.09f * dt; } else d.At.Y -= dt * (d.Kind == Splash ? 0.006f : d.Size * (0.25f + 2.2f * d.Run * d.Run) * 0.7f);
            }
            Mesh.Clear(); if (haze > 0.01f) Quad(0, 0, 1, 1, new Vector4(1, 1, 1, haze), clock, 0, Haze);
            for (int i = 0; i < count; i++) { var d = drops[i]; Quad(d.At.X, d.At.Y, d.Size, d.Kind == Bead ? d.Size * 1.5f : d.Size, Vector4.One, d.Run, d.Age / d.Life, d.Kind); }
            if (pulse > 0.004f) Quad(0, 0, 1, 1, new Vector4(0.10f, 0.002f, 0.003f, pulse * 0.62f), 0.72f - 0.10f * pulse, 0.62f, 1);
            if (tunnel > 0.004f) Quad(0, 0, 1, 1, new Vector4(0, 0, 0, MathF.Min(1, tunnel * 1.3f)), 1.15f - 0.75f * tunnel, 0.25f, 1);
            if (fade > 0.002f) Quad(0, 0, 1, 1, new Vector4(fadeColor, fade), 0, 0, 0);
            return Mesh.VertexCount > 0;
        }

        void Quad(float x, float y, float w, float h, Vector4 color, float a, float b, float kind)
        {
            int v = Mesh.VertexCount; if (v + 4 > Mesh.Positions.Length) return;
            for (int k = 0; k < 4; k++)
            {
                float cx = k == 1 || k == 2 ? 1 : -1, cy = k > 1 ? 1 : -1; int i = Mesh.VertexCount++;
                Mesh.Positions[i] = new Vector3(x + cx * w, y + cy * h, 0); Mesh.Colors[i] = color; Mesh.Uv0[i] = new Vector4(cx, cy, a, b); Mesh.Uv1[i] = new Vector4(kind, w, h, 0);
            }
            Mesh.Quad(v, v + 1, v + 2, v + 3);
        }
    }
}
