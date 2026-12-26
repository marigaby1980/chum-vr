using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    public enum RecipeStatus : byte
    {
        Locked,         // not learned yet
        Missing,        // something on the list is short
        NeedsStation,   // everything is there, but it has to be made at a fire, bench or forge
        Ready,
    }

    /// <summary>Where the nearest station of a kind is.</summary>
    public struct StationView
    {
        public int Id;              // 0 = there is none anywhere
        public bool InReach;        // close enough to work at
        public bool Ready;          // and, for fires, lit
        public float Distance;      // metres
        public float Bearing;       // radians, clockwise from where the player looks
    }

    /// <summary>
    /// What the craft board needs to know, worked out a few times a second instead of once per card per frame: how each recipe
    /// stands and where the stations are. The rules themselves are CraftingRules, the same ones the server obeys.
    /// </summary>
    public sealed class CraftLedger
    {
        const float LookFor = 900f;     // stations further away than this do not exist as far as the board is concerned
        readonly CraftCheck[] checks;
        readonly int[] indexOf = new int[1024];
        readonly StationView[] stations = new StationView[4];
        readonly int[] readyIn = new int[5], knownIn = new int[5], totalIn = new int[5];

        /// <summary>Chests that crafting could draw from but whose contents this client has not seen. Open them to learn.</summary>
        public readonly List<int> UnseenChests = new List<int>();
        public int Ready { get; private set; }

        public CraftLedger()
        {
            var all = RecipeTable.All;
            checks = new CraftCheck[all.Count];
            for (int i = 0; i < checks.Length; i++) { checks[i] = new CraftCheck { Recipe = all[i] }; if (all[i].Id < indexOf.Length) indexOf[all[i].Id] = i; }
        }

        public void Refresh(WorldState world, Inventory inventory, Vector3 head, Vector3 facing)
        {
            Array.Clear(readyIn, 0, readyIn.Length); Array.Clear(knownIn, 0, knownIn.Length); Array.Clear(totalIn, 0, totalIn.Length);
            Ready = 0;
            for (int i = 0; i < checks.Length; i++)
            {
                var c = checks[i];
                CraftingRules.Evaluate(world, inventory, head, c.Recipe, 1, c);
                int cat = (int)c.Recipe.Category;
                totalIn[cat]++;
                if (c.Known) knownIn[cat]++;
                if (Status(c.Recipe) == RecipeStatus.Ready) { readyIn[cat]++; Ready++; }
            }
            for (int s = 1; s < stations.Length; s++)
            {
                var near = CraftingRules.FindStation(world, (Station)s, head) ?? CraftingRules.FindStation(world, (Station)s, head, LookFor);
                if (near == null) { stations[s] = default; continue; }
                var to = world.WorldPosition(near) - head; to.Y = 0;
                float d = to.Length(); bool reach = Vector3.Distance(world.WorldPosition(near), head) <= CraftingRules.StationReach;
                stations[s] = new StationView
                {
                    Id = near.Id, InReach = reach, Ready = reach && CraftingRules.IsReady(near), Distance = d,
                    Bearing = MathF.Atan2(to.X * facing.Z - to.Z * facing.X, to.X * facing.X + to.Z * facing.Z),
                };
            }
            stations[0] = new StationView { InReach = true, Ready = true };

            UnseenChests.Clear();
            foreach (var kv in world.Structures)
                if (kv.Value.ContainerId != 0 && CraftingRules.ChestInReach(world, kv.Value, head) && !world.Containers.ContainsKey(kv.Value.ContainerId)) UnseenChests.Add(kv.Value.ContainerId);
        }

        public CraftCheck Check(RecipeDef r) => checks[r.Id < indexOf.Length ? indexOf[r.Id] : 0];
        public StationView At(Station s) => stations[(int)s];
        public int ReadyIn(RecipeCategory c) => readyIn[(int)c];
        public int KnownIn(RecipeCategory c) => knownIn[(int)c];
        public int TotalIn(RecipeCategory c) => totalIn[(int)c];

        public RecipeStatus Status(RecipeDef r)
        {
            var c = Check(r);
            if (!c.Known) return RecipeStatus.Locked;
            if (c.CanMake < 1) return RecipeStatus.Missing;
            return c.StationReady ? RecipeStatus.Ready : RecipeStatus.NeedsStation;
        }
    }
}
