using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Whoever watches their own body being torn apart should be able to see it. An animal that gets between the two, or right before the eyes, is
    /// drawn somewhat to the side, all of it and gently. Only for the one who watches: the rules and everybody else know nothing of it.
    /// </summary>
    public static class SightLine
    {
        /// <summary>Free on every side of the line, in metres; how much shorter than the way to the body the line is, for the mouths that are busy there; and the furthest an animal is ever moved.</summary>
        public const float Free = 0.40f, Short = 0.50f, Furthest = 5;
        const float Fastest = 7, Back = 0.9f; // m/s out of the way, and the share of it that is given back each second

        /// <summary>One stretch of an animal: a round bar between two points.</summary>
        public struct Bar { public Vector3 A, B; public float Ra, Rb; public Bar(Vector3 a, float ra, Vector3 b, float rb) { A = a; B = b; Ra = ra; Rb = rb; } }

        /// <summary>How far to the side it goes now. last: what this returned a moment ago. The bars are where the animal really is.</summary>
        public static Vector3 Step(Vector3 eye, Vector3 body, ReadOnlySpan<Bar> animal, Vector3 last, float dt)
        {
            var line = body - eye; float length = line.Length(); if (!(length > 0.05f)) return Rest(last, dt);
            var ahead = line / length; var end = eye + ahead * MathF.Max(0.1f, length - Short);
            // From where it was, a little back towards where it belongs, and out again as far as it must: so it never changes sides at once.
            var to = last * MathF.Max(0, 1 - Back * dt);
            for (int pass = 0; pass < 8; pass++)
            {
                float worst = 0.004f; var way = Vector3.Zero;
                for (int i = 0; i < animal.Length; i++)
                {
                    ref readonly var b = ref animal[i]; Nearest(eye, end, b.A + to, b.B + to, out float s, out float u);
                    var gap = Vector3.Lerp(b.A, b.B, u) + to - Vector3.Lerp(eye, end, s); float far = gap.Length(), need = b.Ra + (b.Rb - b.Ra) * u + Free, lacks = need - far; if (lacks <= worst) continue;
                    worst = lacks; way = (far > 0.03f ? gap / far : Across(ahead, b.B - b.A, to)) * lacks;
                }
                if (way == Vector3.Zero) break; to += way;
            }
            float l = to.Length(); if (l > Furthest) to *= Furthest / l;
            var move = to - last; float m = move.Length(), most = Fastest * dt; return m > most ? last + move * (most / m) : to;
        }

        /// <summary>Nobody is watching any more.</summary>
        public static Vector3 Rest(Vector3 last, float dt) { var to = last * MathF.Exp(-2.5f * dt); return to.LengthSquared() < 1e-5f ? Vector3.Zero : to; }

        // Right through the middle: the shortest way out is across both, rather down than up, where there is more room and less to see.
        static Vector3 Across(Vector3 ahead, Vector3 spine, Vector3 before)
        {
            var n = Vector3.Cross(ahead, spine); if (n.LengthSquared() < 1e-4f * spine.LengthSquared()) n = Vector3.Cross(ahead, Vector3.UnitY); if (n.LengthSquared() < 1e-6f) n = Vector3.UnitX;
            n = Vector3.Normalize(n); return Vector3.Dot(n, before * 4 - Vector3.UnitY) < 0 ? -n : n;
        }

        /// <summary>Where two stretches come nearest to each other, as shares of their lengths.</summary>
        static void Nearest(Vector3 p, Vector3 q, Vector3 a, Vector3 b, out float s, out float u)
        {
            var d = q - p; var e = b - a; var r = p - a; float dd = Vector3.Dot(d, d), ee = Vector3.Dot(e, e), f = Vector3.Dot(e, r), c = Vector3.Dot(d, r), de = Vector3.Dot(d, e), both = dd * ee - de * de;
            s = both > 1e-7f * dd * ee ? Math.Clamp((de * f - c * ee) / both, 0, 1) : 0; u = ee > 1e-9f ? (de * s + f) / ee : 0;
            if (u < 0) { u = 0; s = Math.Clamp(-c / dd, 0, 1); } else if (u > 1) { u = 1; s = Math.Clamp((de - c) / dd, 0, 1); }
        }
    }
}
