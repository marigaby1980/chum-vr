using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>What sticks to the lens. Positions are in view units, -1..1 across the picture, so it needs no camera.</summary>
    public sealed class VisorSim
    {
        struct Drop { public Vector2 At; public float Size, Age, Life, Run; public bool Splash; }
        readonly Drop[] drops = new Drop[40]; int count; uint seed = 77;
        float danger, beat, tunnel, fade, pulse; Vector3 fadeColor;
        public readonly MeshData Mesh = new MeshData(48 * 4, 48 * 6, false, true, 2);

        float R() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFFFF) / 16777216f; }

        /// <summary>A little is a few drops. A lot comes with splashes as big as a fist, at the rim: the middle of the view must stay usable.</summary>
        public void Blood(float amount)
        {
            amount = Math.Clamp(amount, 0, 1); int small = (int)MathF.Ceiling(amount * 14), big = amount > 0.4f ? 1 + (int)((amount - 0.4f) * 4) : 0;
            for (int i = 0; i < small + big; i++)
            {
                bool splash = i < big; float a = R() * 6.2832f, r = splash ? 0.80f + 0.25f * R() : 0.45f + 0.55f * MathF.Sqrt(R()); int k = count < drops.Length ? count++ : (int)(R() * (drops.Length - 1));
                drops[k] = new Drop { At = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, Size = splash ? 0.20f + 0.16f * R() : 0.035f * (0.5f + 1.6f * R() * R()), Life = splash ? 4 + 3 * R() : 3 + 4 * R(), Run = R(), Splash = splash };
            }
        }

        /// <summary>Rinses blood off. It leaves no drops of its own: there is no lens in front of an eye for them to sit on.</summary>
        public void Water(float amount) { if (amount > 0.6f) for (int i = 0; i < count; i++) drops[i].Age += 1.5f; }
        public void Danger(float level, float heartbeat) { danger = level; beat = heartbeat; }
        public void Tunnel(float level) => tunnel = level;
        public void Fade(float level, Vector3 linearColor) { fade = level; fadeColor = linearColor; }

        /// <summary>False when there is nothing to draw.</summary>
        public bool Step(float dt)
        {
            pulse += (danger * (0.55f + 0.45f * beat) - pulse) * MathF.Min(1, dt * 12);
            for (int i = 0; i < count; i++)
            {
                ref var d = ref drops[i]; d.Age += dt; if (d.Age >= d.Life) { drops[i--] = drops[--count]; continue; }
d.At.Y -= dt * (d.Splash ? 0.006f : d.Size * (0.25f + 2.2f * d.Run * d.Run) * 0.7f);
            }
            Mesh.Clear();
            for (int i = 0; i < count; i++) { var d = drops[i]; float tall = d.Splash ? 1 : 1.5f; Quad(d.At.X, d.At.Y, d.Size, d.Size * tall, Vector4.One, d.Run, d.Age / d.Life, d.Splash ? 3 : 2); }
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
