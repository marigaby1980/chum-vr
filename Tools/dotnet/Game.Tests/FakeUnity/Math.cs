// A small stand-in for the parts of UnityEngine our game code uses, so that code can be run and tested without the Editor.
// Same names, same conventions (left-handed, Euler order Z X Y, degrees). It is not a copy of Unity: only behaviour we rely on.
using System;

namespace UnityEngine
{
    public static class Mathf
    {
        public const float PI = (float)Math.PI, Deg2Rad = PI / 180f, Rad2Deg = 180f / PI, Infinity = float.PositiveInfinity, Epsilon = 1.401298E-45f;
        public static float Abs(float a) => Math.Abs(a);
        public static int Abs(int a) => Math.Abs(a);
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Min(params float[] v) { float m = v[0]; foreach (var x in v) if (x < m) m = x; return m; }
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Max(params float[] v) { float m = v[0]; foreach (var x in v) if (x > m) m = x; return m; }
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => Clamp(v, 0, 1);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float InverseLerp(float a, float b, float v) => a != b ? Clamp01((v - a) / (b - a)) : 0;
        public static float SmoothStep(float a, float b, float t) { t = Clamp01(t); t = t * t * (3 - 2 * t); return b * t + a * (1 - t); }
        public static float Sin(float f) => MathF.Sin(f);
        public static float Cos(float f) => MathF.Cos(f);
        public static float Tan(float f) => MathF.Tan(f);
        public static float Asin(float f) => MathF.Asin(f);
        public static float Acos(float f) => MathF.Acos(f);
        public static float Atan(float f) => MathF.Atan(f);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static float Sqrt(float f) => MathF.Sqrt(f);
        public static float Pow(float f, float p) => MathF.Pow(f, p);
        public static float Exp(float f) => MathF.Exp(f);
        public static float Log(float f) => MathF.Log(f);
        public static float Log(float f, float b) => MathF.Log(f, b);
        public static float Sign(float f) => f >= 0 ? 1 : -1;
        public static float Floor(float f) => MathF.Floor(f);
        public static float Ceil(float f) => MathF.Ceiling(f);
        public static float Round(float f) => MathF.Round(f);
        public static int FloorToInt(float f) => (int)MathF.Floor(f);
        public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
        public static int RoundToInt(float f) => (int)MathF.Round(f);
        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0, length);
        public static float PingPong(float t, float length) { t = Repeat(t, length * 2); return length - Abs(t - length); }
        public static float DeltaAngle(float current, float target) { float d = Repeat(target - current, 360); if (d > 180) d -= 360; return d; }
        public static float LerpAngle(float a, float b, float t) { float d = Repeat(b - a, 360); if (d > 180) d -= 360; return a + d * Clamp01(t); }
        public static float MoveTowards(float current, float target, float maxDelta) => Abs(target - current) <= maxDelta ? target : current + Sign(target - current) * maxDelta;
        public static float MoveTowardsAngle(float current, float target, float maxDelta) { float d = DeltaAngle(current, target); if (-maxDelta < d && d < maxDelta) return target; return MoveTowards(current, current + d, maxDelta); }
        public static bool Approximately(float a, float b) => Abs(b - a) < Max(1E-06f * Max(Abs(a), Abs(b)), Epsilon * 8);
        public static float PerlinNoise(float x, float y)
        {
            float H(int i, int j) { unchecked { uint h = (uint)(i * 374761393 + j * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h & 0xFFFF) / 65535f; } }
            int x0 = FloorToInt(x), y0 = FloorToInt(y); float u = x - x0, v = y - y0; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            return Lerp(Lerp(H(x0, y0), H(x0 + 1, y0), u), Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), u), v);
        }
        public static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float maxSpeed, float dt)
        {
            smoothTime = Max(0.0001f, smoothTime); float o = 2 / smoothTime, x = o * dt, e = 1 / (1 + x + 0.48f * x * x + 0.235f * x * x * x);
            float c = Clamp(current - target, -maxSpeed * smoothTime, maxSpeed * smoothTime), t0 = target; target = current - c;
            float temp = (velocity + o * c) * dt; velocity = (velocity - o * temp) * e; float r = target + (c + temp) * e;
            if (t0 - current > 0 == r > t0) { r = t0; velocity = (r - t0) / dt; }
            return r;
        }
        public static float SmoothDamp(float current, float target, ref float velocity, float smoothTime) => SmoothDamp(current, target, ref velocity, smoothTime, Infinity, Time.deltaTime);
    }

    public struct Vector2 : IEquatable<Vector2>
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2(0, 0);
        public static Vector2 one => new Vector2(1, 1);
        public static Vector2 up => new Vector2(0, 1);
        public static Vector2 right => new Vector2(1, 0);
        public float magnitude => MathF.Sqrt(x * x + y * y);
        public float sqrMagnitude => x * x + y * y;
        public Vector2 normalized { get { float m = magnitude; return m > 1E-05f ? this / m : zero; } }
        public void Normalize() => this = normalized;
        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { t = Mathf.Clamp01(t); return a + (b - a) * t; }
        public static Vector2 ClampMagnitude(Vector2 v, float m) => v.sqrMagnitude > m * m ? v.normalized * m : v;
        public static Vector2 MoveTowards(Vector2 a, Vector2 b, float d) { var v = b - a; float m = v.magnitude; return m <= d || m == 0 ? b : a + v / m * d; }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static bool operator ==(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 9.99999944E-11f;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
        public bool Equals(Vector2 o) => x == o.x && y == o.y;
        public override bool Equals(object o) => o is Vector2 v && Equals(v);
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode() << 2;
        public override string ToString() => $"({x:0.00}, {y:0.00})";
    }

    public struct Vector3 : IEquatable<Vector3>
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0; }
        public float this[int i] { get => i == 0 ? x : i == 1 ? y : z; set { if (i == 0) x = value; else if (i == 1) y = value; else z = value; } }
        public static Vector3 zero => default;
        public static Vector3 one => new Vector3(1, 1, 1);
        public static Vector3 up => new Vector3(0, 1, 0);
        public static Vector3 down => new Vector3(0, -1, 0);
        public static Vector3 forward => new Vector3(0, 0, 1);
        public static Vector3 back => new Vector3(0, 0, -1);
        public static Vector3 right => new Vector3(1, 0, 0);
        public static Vector3 left => new Vector3(-1, 0, 0);
        public float magnitude => MathF.Sqrt(x * x + y * y + z * z);
        public float sqrMagnitude => x * x + y * y + z * z;
        public Vector3 normalized { get { float m = magnitude; return m > 1E-05f ? this / m : zero; } }
        public void Normalize() => this = normalized;
        public void Set(float nx, float ny, float nz) { x = nx; y = ny; z = nz; }
        public void Scale(Vector3 s) { x *= s.x; y *= s.y; z *= s.z; }
        public static Vector3 Normalize(Vector3 v) => v.normalized;
        public static float Magnitude(Vector3 v) => v.magnitude;
        public static float SqrMagnitude(Vector3 v) => v.sqrMagnitude;
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { t = Mathf.Clamp01(t); return a + (b - a) * t; }
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
        public static Vector3 Slerp(Vector3 a, Vector3 b, float t)
        {
            float ma = a.magnitude, mb = b.magnitude; if (ma < 1e-6f || mb < 1e-6f) return Lerp(a, b, t);
            return Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, b), t) * (a / ma) * Mathf.Lerp(ma, mb, t);
        }
        public static Vector3 MoveTowards(Vector3 a, Vector3 b, float d) { var v = b - a; float m = v.magnitude; return m <= d || m == 0 ? b : a + v / m * d; }
        public static Vector3 ClampMagnitude(Vector3 v, float m) => v.sqrMagnitude > m * m ? v.normalized * m : v;
        public static Vector3 Project(Vector3 v, Vector3 n) { float s = Dot(n, n); return s < Mathf.Epsilon ? zero : n * (Dot(v, n) / s); }
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n) { float s = Dot(n, n); return s < Mathf.Epsilon ? v : v - n * (Dot(v, n) / s); }
        public static Vector3 Reflect(Vector3 d, Vector3 n) => d - n * (2 * Dot(n, d));
        public static float Angle(Vector3 a, Vector3 b) { float m = MathF.Sqrt(a.sqrMagnitude * b.sqrMagnitude); return m < 1E-15f ? 0 : MathF.Acos(Mathf.Clamp(Dot(a, b) / m, -1, 1)) * Mathf.Rad2Deg; }
        public static float SignedAngle(Vector3 a, Vector3 b, Vector3 axis) => Angle(a, b) * Mathf.Sign(Dot(axis, Cross(a, b)));
        public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Min(a.z, b.z));
        public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y), Mathf.Max(a.z, b.z));
        public static Vector3 SmoothDamp(Vector3 c, Vector3 t, ref Vector3 v, float s) { c.x = Mathf.SmoothDamp(c.x, t.x, ref v.x, s); c.y = Mathf.SmoothDamp(c.y, t.y, ref v.y, s); c.z = Mathf.SmoothDamp(c.z, t.z, ref v.z, s); return c; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 9.99999944E-11f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public bool Equals(Vector3 o) => x == o.x && y == o.y && z == o.z;
        public override bool Equals(object o) => o is Vector3 v && Equals(v);
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode() << 2 ^ z.GetHashCode() >> 2;
        public override string ToString() => $"({x:0.000}, {y:0.000}, {z:0.000})";
        public string ToString(string f) => $"({x.ToString(f)}, {y.ToString(f)}, {z.ToString(f)})";
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z = 0, float w = 0) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Vector4 zero => default;
        public static implicit operator Vector4(Vector3 v) => new Vector4(v.x, v.y, v.z, 0);
        public static implicit operator Vector3(Vector4 v) => new Vector3(v.x, v.y, v.z);
        public static implicit operator Vector2(Vector4 v) => new Vector2(v.x, v.y);
    }

    public struct Vector2Int { public int x, y; public Vector2Int(int x, int y) { this.x = x; this.y = y; } }

    public struct Quaternion : IEquatable<Quaternion>
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0, 0, 0, 1);
        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        public Quaternion normalized { get { float m = MathF.Sqrt(Dot(this, this)); return m < 1e-9f ? identity : new Quaternion(x / m, y / m, z / m, w / m); } }
        public static Quaternion Normalize(Quaternion q) => q.normalized;
        public void Normalize() => this = normalized;
        public static Quaternion Inverse(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);
        public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            float X = q.x * 2, Y = q.y * 2, Z = q.z * 2, xx = q.x * X, yy = q.y * Y, zz = q.z * Z, xy = q.x * Y, xz = q.x * Z, yz = q.y * Z, wx = q.w * X, wy = q.w * Y, wz = q.w * Z;
            return new Vector3((1 - (yy + zz)) * v.x + (xy - wz) * v.y + (xz + wy) * v.z, (xy + wz) * v.x + (1 - (xx + zz)) * v.y + (yz - wx) * v.z, (xz - wy) * v.x + (yz + wx) * v.y + (1 - (xx + yy)) * v.z);
        }
        public static Quaternion AngleAxis(float degrees, Vector3 axis)
        {
            axis = axis.normalized; if (axis == Vector3.zero) return identity;
            float h = degrees * Mathf.Deg2Rad / 2, s = MathF.Sin(h); return new Quaternion(axis.x * s, axis.y * s, axis.z * s, MathF.Cos(h));
        }
        public static Quaternion Euler(float x, float y, float z) => AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);
        public static Quaternion Euler(Vector3 e) => Euler(e.x, e.y, e.z);
        public Vector3 eulerAngles
        {
            get
            {
                var q = normalized; float sx = Mathf.Clamp(2 * (q.w * q.x - q.y * q.z), -1, 1), ex, ey, ez;
                if (MathF.Abs(sx) > 0.99999f) { ex = MathF.CopySign(MathF.PI / 2, sx); ey = 2 * MathF.Atan2(q.y, q.w); ez = 0; if (ey > MathF.PI) ey -= 2 * MathF.PI; }
                else { ex = MathF.Asin(sx); ey = MathF.Atan2(2 * (q.x * q.z + q.w * q.y), 1 - 2 * (q.x * q.x + q.y * q.y)); ez = MathF.Atan2(2 * (q.x * q.y + q.w * q.z), 1 - 2 * (q.x * q.x + q.z * q.z)); }
                float N(float r) { float d = r * Mathf.Rad2Deg % 360; return d < 0 ? d + 360 : d; }
                return new Vector3(N(ex), N(ey), N(ez));
            }
            set => this = Euler(value);
        }
        public void ToAngleAxis(out float angle, out Vector3 axis)
        {
            var q = normalized; if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            angle = 2 * MathF.Acos(Mathf.Clamp(q.w, -1, 1)) * Mathf.Rad2Deg; float s = MathF.Sqrt(MathF.Max(0, 1 - q.w * q.w)); axis = s < 1e-5f ? Vector3.right : new Vector3(q.x, q.y, q.z) / s;
        }
        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            var f = forward.normalized; if (f == Vector3.zero) return identity;
            var r = Vector3.Cross(up, f); if (r.sqrMagnitude < 1e-10f) return FromToRotation(Vector3.forward, f);
            r.Normalize(); var u = Vector3.Cross(f, r); return FromAxes(r, u, f);
        }
        internal static Quaternion FromAxes(Vector3 r, Vector3 u, Vector3 f)
        {
            float m00 = r.x, m01 = u.x, m02 = f.x, m10 = r.y, m11 = u.y, m12 = f.y, m20 = r.z, m21 = u.z, m22 = f.z, t = m00 + m11 + m22, s; Quaternion q;
            if (t > 0) { s = MathF.Sqrt(t + 1) * 2; q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, s / 4); }
            else if (m00 > m11 && m00 > m22) { s = MathF.Sqrt(1 + m00 - m11 - m22) * 2; q = new Quaternion(s / 4, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s); }
            else if (m11 > m22) { s = MathF.Sqrt(1 + m11 - m00 - m22) * 2; q = new Quaternion((m01 + m10) / s, s / 4, (m12 + m21) / s, (m02 - m20) / s); }
            else { s = MathF.Sqrt(1 + m22 - m00 - m11) * 2; q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, s / 4, (m10 - m01) / s); }
            return q.normalized;
        }
        public static Quaternion FromToRotation(Vector3 a, Vector3 b)
        {
            a = a.normalized; b = b.normalized; float d = Vector3.Dot(a, b);
            if (d > 0.999999f) return identity;
            if (d < -0.999999f) { var ax = Vector3.Cross(Vector3.right, a); if (ax.sqrMagnitude < 1e-6f) ax = Vector3.Cross(Vector3.up, a); return AngleAxis(180, ax); }
            var c = Vector3.Cross(a, b); return new Quaternion(c.x, c.y, c.z, 1 + d).normalized;
        }
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            float d = Dot(a, b); if (d < 0) { b = new Quaternion(-b.x, -b.y, -b.z, -b.w); d = -d; }
            float ka = 1 - t, kb = t; if (d < 0.9995f) { float o = MathF.Acos(d), s = MathF.Sin(o); ka = MathF.Sin((1 - t) * o) / s; kb = MathF.Sin(t * o) / s; }
            return new Quaternion(a.x * ka + b.x * kb, a.y * ka + b.y * kb, a.z * ka + b.z * kb, a.w * ka + b.w * kb).normalized;
        }
        public static Quaternion Lerp(Quaternion a, Quaternion b, float t) => Slerp(a, b, t);
        public static float Angle(Quaternion a, Quaternion b) { float d = MathF.Min(MathF.Abs(Dot(a, b)), 1); return d > 0.999999f ? 0 : MathF.Acos(d) * 2 * Mathf.Rad2Deg; }
        public static Quaternion RotateTowards(Quaternion a, Quaternion b, float deg) { float n = Angle(a, b); return n == 0 ? b : SlerpUnclamped(a, b, MathF.Min(1, deg / n)); }
        public static bool operator ==(Quaternion a, Quaternion b) => Dot(a, b) > 0.999999f;
        public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);
        public bool Equals(Quaternion o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override bool Equals(object o) => o is Quaternion q && Equals(q);
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode() << 2 ^ z.GetHashCode() >> 2 ^ w.GetHashCode() >> 1;
        public override string ToString() => $"({x:0.000}, {y:0.000}, {z:0.000}, {w:0.000})";
    }

    public struct Matrix4x4
    {
        public float m00, m01, m02, m03, m10, m11, m12, m13, m20, m21, m22, m23, m30, m31, m32, m33;
        public static Matrix4x4 identity => TRS(Vector3.zero, Quaternion.identity, Vector3.one);
        public static Matrix4x4 TRS(Vector3 p, Quaternion q, Vector3 s)
        {
            Vector3 a = q * Vector3.right * s.x, b = q * Vector3.up * s.y, c = q * Vector3.forward * s.z;
            return new Matrix4x4 { m00 = a.x, m10 = a.y, m20 = a.z, m01 = b.x, m11 = b.y, m21 = b.z, m02 = c.x, m12 = c.y, m22 = c.z, m03 = p.x, m13 = p.y, m23 = p.z, m33 = 1 };
        }
        public Vector3 MultiplyPoint3x4(Vector3 v) => new Vector3(m00 * v.x + m01 * v.y + m02 * v.z + m03, m10 * v.x + m11 * v.y + m12 * v.z + m13, m20 * v.x + m21 * v.y + m22 * v.z + m23);
        public Vector3 MultiplyVector(Vector3 v) => new Vector3(m00 * v.x + m01 * v.y + m02 * v.z, m10 * v.x + m11 * v.y + m12 * v.z, m20 * v.x + m21 * v.y + m22 * v.z);
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1, 1, 1);
        public static Color black => new Color(0, 0, 0);
        public static Color clear => new Color(0, 0, 0, 0);
        public static Color red => new Color(1, 0, 0);
        public static Color green => new Color(0, 1, 0);
        public Color linear => this;
        public static Color Lerp(Color a, Color b, float t) { t = Mathf.Clamp01(t); return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t); }
        public static Color operator *(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a * k);
        public static implicit operator Vector4(Color c) => new Vector4(c.r, c.g, c.b, c.a);
    }

    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f); }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
        public bool Contains(Vector2 p) => p.x >= x && p.x < x + width && p.y >= y && p.y < y + height;
    }

    public struct Bounds
    {
        public Vector3 center, extents;
        public Bounds(Vector3 center, Vector3 size) { this.center = center; extents = size * 0.5f; }
        public Vector3 size { get => extents * 2; set => extents = value * 0.5f; }
        public Vector3 min => center - extents;
        public Vector3 max => center + extents;
        public void SetMinMax(Vector3 a, Vector3 b) { extents = (b - a) * 0.5f; center = a + extents; }
        public void Encapsulate(Vector3 p) => SetMinMax(Vector3.Min(min, p), Vector3.Max(max, p));
        public void Encapsulate(Bounds b) { Encapsulate(b.min); Encapsulate(b.max); }
        public void Expand(float a) => extents += Vector3.one * (a * 0.5f);
        public bool Contains(Vector3 p) => p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y && p.z >= min.z && p.z <= max.z;
        public Vector3 ClosestPoint(Vector3 p) => Vector3.Max(min, Vector3.Min(max, p));
    }

    public struct Ray { public Vector3 origin, direction; public Ray(Vector3 o, Vector3 d) { origin = o; direction = d.normalized; } public Vector3 GetPoint(float d) => origin + direction * d; }

    public struct Plane
    {
        public Vector3 normal; public float distance;
        public Plane(Vector3 n, Vector3 p) { normal = n.normalized; distance = -Vector3.Dot(normal, p); }
        public bool Raycast(Ray r, out float enter) { float vd = Vector3.Dot(r.direction, normal), nd = -Vector3.Dot(r.origin, normal) - distance; if (Mathf.Approximately(vd, 0)) { enter = 0; return false; } enter = nd / vd; return enter > 0; }
        public float GetDistanceToPoint(Vector3 p) => Vector3.Dot(normal, p) + distance;
    }

    public static class Random
    {
        static System.Random rng = new System.Random(1);
        public static void InitState(int seed) => rng = new System.Random(seed);
        public static float value => (float)rng.NextDouble();
        public static float Range(float a, float b) => a + (b - a) * value;
        public static int Range(int a, int b) => a >= b ? a : rng.Next(a, b);
        public static Vector3 insideUnitSphere { get { for (; ; ) { var v = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)); if (v.sqrMagnitude <= 1) return v; } } }
        public static Vector3 onUnitSphere { get { for (; ; ) { var v = insideUnitSphere; if (v.sqrMagnitude > 0.01f) return v.normalized; } } }
        public static Vector2 insideUnitCircle { get { for (; ; ) { var v = new Vector2(Range(-1f, 1f), Range(-1f, 1f)); if (v.sqrMagnitude <= 1) return v; } } }
    }
}
