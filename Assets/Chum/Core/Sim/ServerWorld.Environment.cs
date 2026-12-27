using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Time of day, wind and storms, what the current brings, and things growing back.
    public sealed partial class ServerWorld
    {
        double nextWeather, stormEnds; float stormPeak, windWant, windHeadingWant;
        double nextWind, nextFlotsam;

        void InitEnvironment()
        {
            nextWeather = SimTuning.FirstStorm * rng.Range(0.8f, 1.4f); nextFlotsam = 20; nextWind = 0;
            State.WindHeading = windHeadingWant = rng.Range(-0.8f, 0.8f) + 0.5f; State.WindSpeed = windWant = 5; // mostly north-east, the way the current goes
        }

        void TickEnvironment()
        {
            if (!Config.FreezeTime)
            {
                bool night = State.IsNight;
                State.Hour += dt / (night ? SimTuning.NightShareOfHour : SimTuning.DayShareOfHour);
                if (State.Hour >= 24) State.Hour -= 24;
            }
            if (Now >= nextWeather)
            {
                stormPeak = rng.Range(0.45f, 1f); stormEnds = Now + rng.Range(SimTuning.StormMin, SimTuning.StormMax);
                nextWeather = stormEnds + rng.Range(SimTuning.CalmMin, SimTuning.CalmMax);
            }
            State.Storm01 = SimMath.Approach(State.Storm01, Now < stormEnds ? stormPeak : 0, dt / SimTuning.StormRise);
            if (Now >= nextWind) { nextWind = Now + rng.Range(25f, 50f); windWant = rng.Range(3f, 8f); windHeadingWant += rng.Range(-0.5f, 0.5f); }
            State.WindSpeed = SimMath.Approach(State.WindSpeed, windWant + 8 * State.Storm01, 0.25f * dt);
            State.WindHeading = SimMath.WrapAngle(State.WindHeading + Math.Clamp(SimMath.WrapAngle(windHeadingWant - State.WindHeading), -0.03f * dt, 0.03f * dt));
            if (Now >= nextFlotsam) { nextFlotsam = Now + rng.Range(SimTuning.FlotsamMin, SimTuning.FlotsamMax); BringFlotsam(); }
        }

        // ------------------------------------------------------------------ flotsam

        void BringFlotsam()
        {
            int adrift = 0;
            for (int i = 0; i < loose.Count; i++) if (!loose[i].Gone && (loose[i].S.ContainerKind == ContainerKind.FlotsamCrate || loose[i].S.ContainerKind == ContainerKind.FlotsamBarrel)) adrift++;
            if (adrift >= SimTuning.MaxFlotsam || active.Count == 0 || Config.Quiet) return;
            // Either upstream of the island, so that it comes past the beaches, or upstream of somebody out at sea.
            var near = active[rng.Range(0, active.Count)].Head; bool out_ = SimMath.Flat(near).Length() > SimTuning.AtSeaRadius;
            for (int t = 0; t < 12; t++)
            {
                Vector3 at;
                if (out_) { var c = WorldGen.Current(near.X, near.Z); var up = SimMath.SafeNormalize(new Vector3(-c.X, 0, -c.Y), -Vector3.UnitZ); float a = rng.Range(-0.5f, 0.5f); at = near + (up * MathF.Cos(a) + new Vector3(up.Z, 0, -up.X) * MathF.Sin(a)) * rng.Range(45f, 65f); }
                else { float a = MathF.PI * 1.25f + rng.Range(-0.6f, 0.6f), d = rng.Range(125f, 165f); at = new Vector3(MathF.Sin(a) * d, 0, MathF.Cos(a) * d); }
                if (WorldGen.Depth(at.X, at.Z) < 1.5f || NearHull(at, 3)) continue;
                bool barrel = rng.Chance(0.45f); var finds = barrel ? LooseTable.Barrel : LooseTable.Crate; int kinds = rng.Range(LooseTable.FindsMin, LooseTable.FindsMax + 1);
                var box = NewContainer(barrel ? ContainerKind.FlotsamBarrel : ContainerKind.FlotsamCrate, 6, barrel ? "Barrel" : "Crate");
                for (int k = 0; k < kinds; k++) { var f = Pick(finds); InventoryOps.AddTo(box.Slots, new ItemStack(f.Id, rng.Range(f.Min, f.Max + 1))); }
                at.Y = -0.1f; var l = SpawnLoose(ItemStack.Empty, at, SimMath.Yaw(rng.Range(0f, 6f)), Vector3.Zero, 0);
                l.S.ContainerId = box.Id; l.S.ContainerKind = box.Kind; l.S.Motion = ItemMotion.Floating;
                return;
            }
        }

        LooseTable.Find Pick(LooseTable.Find[] from)
        {
            int all = 0; foreach (var f in from) all += f.Weight;
            int at = rng.Range(0, all); foreach (var f in from) { at -= f.Weight; if (at < 0) return f; }
            return from[0];
        }

        // ------------------------------------------------------------------ nodes

        void InitNodes() { State.Nodes = new NodeState[WorldGen.Nodes.Count]; for (int i = 0; i < State.Nodes.Length; i++) State.Nodes[i].Health01 = 1; }

        void TickNodes()
        {
            var nodes = State.Nodes; double now = Now;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].RegrowAt == 0 || nodes[i].RegrowAt > now) continue;
                if (nodes[i].Health01 > 0) { nodes[i].RegrowAt = 0; continue; } // only its coconuts were gone
                if (Occupied(i)) { nodes[i].RegrowAt = now + 15; continue; }
                nodes[i].Health01 = 1; nodes[i].RegrowAt = 0;
                Emit(new GameEvent { Type = EventType.NodeRegrown, A = i, P = WorldGen.Nodes[i].Position });
            }
        }

        /// <summary>Nothing grows up through a hut or an ape.</summary>
        bool Occupied(int node)
        {
            var at = WorldGen.Nodes[node].Position; float r = NodeTable.Get(WorldGen.Nodes[node].Kind).Radius * WorldGen.Nodes[node].Scale;
            for (int i = 0; i < active.Count; i++) if (SimMath.FlatDistance(active[i].Head, at) < r + 0.6f) return true;
            foreach (var kv in State.Structures) if (kv.Value.RaftId == 0 && SimMath.FlatDistance(kv.Value.Position, at) < r + 0.8f) return true;
            return false;
        }

        /// <summary>Takes this much health off a node and hands out what that shakes loose.</summary>
        void WorkNode(Player p, int i, float share, Vector3 at)
        {
            ref var n = ref State.Nodes[i]; var place = WorldGen.Nodes[i]; var def = NodeTable.Get(place.Kind); bool pulled = NodeTable.IsHandPulled(place.Kind);
            float before = n.Health01; n.Health01 = MathF.Max(0, before - share); if (n.Health01 < 0.004f) n.Health01 = 0;
            Emit(new GameEvent { Type = EventType.NodeHit, A = i, B = p.Id, F = share * def.Health, P = at });
            int stages = pulled ? 1 : Quarters(before) - Quarters(n.Health01);
            for (int k = 0; k < stages; k++) foreach (var y in def.YieldPerStage) Got(p, new ItemStack(y.Id, y.Count));
            if (n.Health01 > 0) return;
            foreach (var y in def.YieldOnBreak) Got(p, new ItemStack(y.Id, y.Count));
            var fall = SimMath.SafeNormalize(SimMath.Flat(place.Position - p.Head), Vector3.UnitZ);
            if (place.Kind == NodeKind.PalmTree && n.RegrowAt == 0)
                for (int k = 0; k < NodeTable.CoconutsPerPalm; k++) // nobody had picked them: down they come
                    SpawnLoose(new ItemStack(ItemId.Coconut), place.Position + new Vector3(rng.Range(-.4f, .4f), def.Height * place.Scale - 0.6f, rng.Range(-.4f, .4f)), Quaternion.Identity, fall * rng.Range(1f, 3f), 0);
            n.RegrowAt = Now + def.RegrowSeconds * rng.Range(0.9f, 1.15f);
            Emit(new GameEvent { Type = EventType.NodeDepleted, A = i, P = place.Position, V = fall });
        }

        static int Quarters(float health) => (int)MathF.Ceiling(health * 4 - 1e-3f);
    }
}
