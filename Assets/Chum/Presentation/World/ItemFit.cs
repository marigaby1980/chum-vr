using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>How a 3D model sits in a slot of a board: fitted, tipped towards the reader, long things laid across the corner.</summary>
    public static class ItemFit
    {
        /// <summary>Model space to board space. lo and hi: the model's bounds.</summary>
        public static Matrix4x4 OnBoard(in UiElement e, Vector3 lo, Vector3 hi)
        {
            var size = Vector3.Max(hi - lo, new Vector3(1e-3f)); float wide = MathF.Max(size.X, size.Z);
            bool tall = size.Y > 2.1f * wide, longZ = size.Z > 2.1f * MathF.Max(size.X, size.Y), longX = size.X > 2.1f * MathF.Max(size.Y, size.Z);
            var turn = tall ? About(Vector3.UnitZ, -0.72f) * About(Vector3.UnitY, 0.5f + e.Spin)
                : longZ ? About(Vector3.UnitZ, 0.72f) * About(Vector3.UnitY, MathF.PI / 2) * About(Vector3.UnitZ, e.Spin)
                : longX ? About(Vector3.UnitZ, 0.72f) * About(Vector3.UnitX, 0.3f + e.Spin)
                : About(Vector3.UnitX, -0.42f) * About(Vector3.UnitY, 0.6f + e.Spin);
            var min = new Vector3(1e9f); var max = new Vector3(-1e9f);
            for (int i = 0; i < 8; i++) { var p = Vector3.Transform(new Vector3((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z), turn); min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            var span = max - min; float s = MathF.Min(e.W / span.X, e.H / span.Y) * (tall || longX || longZ ? 1.04f : 1.0f); var mid = (min + max) / 2;
            // A relief rather than a full model, and leaning in like everything else that stands out (Ui.shader), so it never hides its neighbours.
            const float flat = 0.45f; float lift = e.Depth * 0.5f + MathF.Min(span.Z * s * flat * 0.5f, 0.012f), lean = 1 - lift * 1.9f;
            return Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(-mid) * Matrix4x4.CreateScale(s, s, s * flat) * Matrix4x4.CreateTranslation(e.X * lean, e.Y * lean, -lift);
        }

        static Quaternion About(Vector3 axis, float angle) => Quaternion.CreateFromAxisAngle(axis, angle);
    }
}
