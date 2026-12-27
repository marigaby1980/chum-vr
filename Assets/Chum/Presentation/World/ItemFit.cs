using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>How a 3D model sits in a slot of a board: fitted, tipped towards the reader, long things laid across the corner.</summary>
    public static class ItemFit
    {
        /// <summary>Metres from the board to the front of the thickest thing on it.</summary>
        public const float Relief = 0.008f;

        /// <summary>Model space to board space. lo and hi: the model's bounds.</summary>
        public static Matrix4x4 OnBoard(in UiElement e, Vector3 lo, Vector3 hi)
        {
            var size = Vector3.Max(hi - lo, new Vector3(1e-3f)); float wide = MathF.Max(size.X, size.Z);
            bool tall = size.Y > 2.1f * wide, longZ = size.Z > 2.1f * MathF.Max(size.X, size.Y), longX = size.X > 2.1f * MathF.Max(size.Y, size.Z);
            var turn = tall ? About(Vector3.UnitZ, -0.72f) * About(Vector3.UnitY, 0.5f + e.Spin)
                : longZ ? About(Vector3.UnitZ, 0.72f) * About(Vector3.UnitY, MathF.PI / 2) * About(Vector3.UnitZ, e.Spin)
                : longX ? About(Vector3.UnitZ, 0.72f) * About(Vector3.UnitX, 0.3f + e.Spin)
                : About(Vector3.UnitX, -0.42f) * About(Vector3.UnitY, 0.6f + e.Spin);
            // How far it reaches each way: halfway between its box and the egg inside the box, because most things have no corners there.
            Vector3 h = (hi - lo) / 2, x = Vector3.Transform(new Vector3(h.X, 0, 0), turn), y = Vector3.Transform(new Vector3(0, h.Y, 0), turn), z = Vector3.Transform(new Vector3(0, 0, h.Z), turn), mid = Vector3.Transform((lo + hi) / 2, turn);
            var span = Vector3.Max(Vector3.Abs(x) + Vector3.Abs(y) + Vector3.Abs(z) + Vector3.SquareRoot(x * x + y * y + z * z), new Vector3(1e-3f)); float s = MathF.Min(e.W / span.X, e.H / span.Y);
            // A relief, not a full model: nothing stands out further than Relief, so it stays in its slot from wherever you look, and what is printed over
            // it (UiPainter.Print) stays readable. It leans in like everything else that stands out (Ui.shader).
            float flat = MathF.Min(0.45f, Relief / (span.Z * s)), lift = e.Depth * 0.5f + span.Z * s * flat * 0.5f, lean = 1 - lift * 1.9f;
            return Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(-mid) * Matrix4x4.CreateScale(s, s, s * flat) * Matrix4x4.CreateTranslation(e.X * lean, e.Y * lean, -lift);
        }

        static Quaternion About(Vector3 axis, float angle) => Quaternion.CreateFromAxisAngle(axis, angle);
    }
}
