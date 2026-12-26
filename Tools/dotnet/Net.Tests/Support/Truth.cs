using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

/// <summary>Remembers where everything really was on the server, so that a client's picture can be held against the same moment.</summary>
sealed class Truth
{
    public sealed class Moment
    {
        public double Time;
        public readonly Dictionary<int, (Vector3 P, Quaternion Q)> Monsters = new(), Rafts = new(), Items = new(), Heads = new();
    }

    readonly Moment[] ring; long count;
    public Truth(int ticks = 60) { ring = new Moment[ticks]; for (int i = 0; i < ticks; i++) ring[i] = new Moment(); }

    public void Record(WorldState s)
    {
        lock (ring)
        {
            var m = ring[count++ % ring.Length];
            m.Time = s.Time;
            m.Monsters.Clear(); m.Rafts.Clear(); m.Items.Clear(); m.Heads.Clear();
            foreach (var x in s.Monsters.Values) m.Monsters[x.Id] = (x.Position, x.Rotation);
            foreach (var x in s.Rafts.Values) m.Rafts[x.Id] = (x.Position, x.Rotation);
            foreach (var x in s.Items.Values) m.Items[x.Id] = (s.WorldPosition(x), s.WorldRotation(x));
            foreach (var x in s.Players.Values) m.Heads[x.Id] = (x.Pose.Head, x.Pose.HeadRot);
        }
    }

    /// <summary>Where one thing was at a moment, blended between ticks. False when that moment or that thing is not on record.</summary>
    public bool At(double time, Func<Moment, Dictionary<int, (Vector3 P, Quaternion Q)>> what, int id, out Vector3 p, out Quaternion q)
    {
        lock (ring)
        {
            for (long i = count - 1; i > 0 && i > count - ring.Length; i--)
            {
                var a = ring[(i - 1) % ring.Length]; var b = ring[i % ring.Length];
                if (a.Time > time || b.Time < time) continue;
                if (!what(a).TryGetValue(id, out var x) || !what(b).TryGetValue(id, out var y)) break;
                float t = (float)((time - a.Time) / Math.Max(1e-9, b.Time - a.Time));
                p = Vector3.Lerp(x.P, y.P, t); q = Quaternion.Slerp(x.Q, y.Q, t);
                return true;
            }
        }
        p = default; q = Quaternion.Identity;
        return false;
    }

    public static float Angle(Quaternion a, Quaternion b) => 2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(a, b)), 0, 1));
}

/// <summary>A pile of measurements.</summary>
sealed class Stat
{
    readonly List<double> all = new List<double>();
    public void Add(double v) => all.Add(v);
    public int Count => all.Count;
    public double Mean { get { double s = 0; foreach (var v in all) s += v; return all.Count == 0 ? 0 : s / all.Count; } }
    public double Max { get { double m = 0; foreach (var v in all) m = Math.Max(m, v); return m; } }
    public double At(double share) { if (all.Count == 0) return 0; all.Sort(); return all[Math.Min(all.Count - 1, (int)(share * all.Count))]; }
    public string Cm => $"mean {Mean * 100:0.00} cm, 95 % {At(0.95) * 100:0.00} cm, 99.9 % {At(0.999) * 100:0.00} cm, worst {Max * 100:0.00} cm (n={Count})";
}
