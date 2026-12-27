using System;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>What the first steps look at, once a frame.</summary>
    public struct LessonFacts
    {
        public float Time;
        public bool Alive;              // in a world, awake, with the picture up
        public bool Busy;               // something hunts, holds or eats you: no time for lessons
        public Vector3 Head; public bool OnFoot; // moving by your own hands: not swimming, not carried by a raft
        public int Raft;                // the raft underfoot, 0 = none
        public Inventory Inv;
        public bool PackOpen, GhostGood, WithFriends, Online, Headset;
    }

    /// <summary>
    /// The first lessons. Each is learned by doing it and then gives way to the next, however long that takes. Whatever is done before its turn
    /// is ticked off without a word. What has been learned is kept in the settings, so neither death nor leaving the game takes it away.
    /// </summary>
    public sealed class FirstSteps
    {
        public const float WalkFor = 6;
        const int All = (1 << StepCard.Count) - 1, Launched = 1 << StepCard.Count; // the raft is in the water, but nobody stood on it yet
        const float CallFor = 9, ProgressFor = 2.5f, DoneFor = 1.9f, Farewell = 8;
        const ToolClass Useful = ToolClass.Chop | ToolClass.Mine | ToolClass.Build | ToolClass.Butcher | ToolClass.Stab; // a torch lights, a paddle paddles: neither is the first tool

        public readonly StepCard Card = new StepCard();
        /// <summary>True in the frame a lesson was learned: time for a sound and a buzz.</summary>
        public bool Ticked { get; private set; }
        public bool On => s.StepsOn && (s.Steps & All) != All;

        readonly PlayerSettings s; int known = -1, current = -1, have; bool wasOn, anchored, died; Vector3 anchor; float walked, callUntil, nagAt, nagGap, until;

        public FirstSteps(PlayerSettings settings) { s = settings; }

        bool Has(Lesson l) => (s.Steps & 1 << (int)l) != 0;
        /// <summary>A square of raft that this player built is in the water.</summary>
        public bool Built() { if (!s.StepsOn || Has(Lesson.Raft) || (s.Steps & Launched) != 0) return false; s.Steps = known = s.Steps | Launched; return true; }
        /// <summary>Will the lesson itself say well done for this one, so that nobody else has to?</summary>
        public bool Teaches(ItemId made) => On && Card.Lesson == Lesson.Hammer && made == ItemId.BuildersHammer || On && Card.Lesson == Lesson.Tool && made == ItemId.StoneAxe;

        /// <summary>Returns true when something was learned and the settings are worth saving.</summary>
        public bool Step(in LessonFacts f)
        {
            Ticked = false; if (!s.StepsOn || !f.Alive) { Card.Show = false; anchored = false; wasOn &= s.StepsOn; died |= !f.Alive; return false; }
            if (!wasOn || s.Steps != known) { wasOn = true; current = -1; walked = 0; Card.Done = false; } // begun, or begun again
            if (died && !f.Busy) { died = false; callUntil = MathF.Max(callUntil, f.Time + CallFor); } // everything is gone, so say again what to do
            Walk(f); int before = s.Steps;
            for (int i = 0; i < StepCard.Count; i++)
            {
                if ((s.Steps & 1 << i) != 0 || !Learned((Lesson)i, f)) continue;
                s.Steps |= 1 << i; if (i != current || f.Busy) continue;
                // What it took has just been used up; the card keeps showing it as gathered.
                Needs((Lesson)i, f); for (int k = 0; k < Card.NeedCount; k++) Card.Needs[k].Have = Card.Needs[k].Need; Card.Done = Ticked = true; Card.DoneAt = f.Time; until = callUntil = f.Time + DoneFor;
            }
            if (Has(Lesson.Raft)) s.Steps |= 1 << (int)Lesson.Supplies | 1 << (int)Lesson.Hammer;
            known = s.Steps; bool changed = known != before;

            if (Card.Done && f.Time >= until) Card.Done = false;
            if (!Card.Done)
            {
                int next = 0; while (next < StepCard.Count && (s.Steps & 1 << next) != 0) next++;
                if (next == StepCard.Count && (current < 0 || current == next && f.Time > until)) { s.StepsOn = wasOn = Card.Show = false; return true; }
                if (next != current) Begin(next, f.Time);
                if (next < StepCard.Count) Say((Lesson)next, f); else { Card.NeedCount = 0; Card.Metres = -1; LessonWords.Say(Card, Lesson.Over, LessonTurn.Start, f.Headset); }
            }
            // Whoever gets stuck is reminded, less and less often. Asking for friends once more is enough.
            if (f.Time > nagAt) { callUntil = MathF.Max(callUntil, f.Time + CallFor * 0.8f); nagGap *= current == (int)Lesson.Invite ? 100 : 1.6f; nagAt = f.Time + nagGap; }
            Card.Call = f.Time < callUntil; Card.Show = !f.Busy; return changed;
        }

        void Begin(int next, float now) { current = next; have = -1; callUntil = now + (next == StepCard.Count ? Farewell : CallFor); if (next == StepCard.Count) until = callUntil; nagGap = 40; nagAt = now + nagGap; }

        // Swaying on the spot is no walk, and neither is being washed ashore somewhere else.
        void Walk(in LessonFacts f)
        {
            float x = f.Head.X - anchor.X, z = f.Head.Z - anchor.Z, far = MathF.Sqrt(x * x + z * z);
            if (!anchored || !f.OnFoot || far > 2) { anchor = f.Head; anchored = f.OnFoot; return; }
            if (far > 0.4f) { walked += far; anchor = f.Head; }
        }

        bool Learned(Lesson l, in LessonFacts f)
        {
            switch (l)
            {
                case Lesson.Walk: return walked >= WalkFor;
                case Lesson.Gather: return Has(Lesson.Tool) || Enough(l, f);
                case Lesson.Pack: return f.PackOpen;
                case Lesson.Tool: return Holds(f.Inv, Useful);
                case Lesson.Supplies: return Enough(l, f);
                case Lesson.Hammer: return InventoryOps.Count(f.Inv, ItemId.BuildersHammer) > 0;
                case Lesson.Raft: return (s.Steps & Launched) != 0 && f.Raft != 0;
                default: return f.WithFriends;
            }
        }

        static bool Holds(Inventory inv, ToolClass kind) => Any(inv.Hands, kind) || Any(inv.Belt, kind) || Any(inv.Pack, kind);
        static bool Any(ItemStack[] slots, ToolClass kind) { for (int i = 0; i < slots.Length; i++) { var d = slots[i].IsEmpty ? null : ItemTable.Get(slots[i].Id); if (d != null && (d.Category == ItemCategory.Tool || d.Category == ItemCategory.Weapon) && (d.Tool & kind) != 0) return true; } return false; }

        void Say(Lesson l, in LessonFacts f)
        {
            Needs(l, f); int got = 0; for (int i = 0; i < Card.NeedCount; i++) got += Card.Needs[i].Have;
            // Every handful that counts brings the card up for a moment.
            if (have >= 0 && got > have) { callUntil = MathF.Max(callUntil, f.Time + ProgressFor); nagAt = f.Time + nagGap; } have = got;
            LessonWords.Say(Card, l, Turn(l, f), f.Headset);
        }

        LessonTurn Turn(Lesson l, in LessonFacts f)
        {
            if (l == Lesson.Raft && (s.Steps & Launched) != 0) return LessonTurn.Climb;
            if (l == Lesson.Invite) return f.Online ? LessonTurn.Start : LessonTurn.Lan;
            if (l < Lesson.Tool) return LessonTurn.Start;
            for (int i = 0; i < Card.NeedCount; i++)
                if (!Card.Needs[i].Enough) switch (Card.Needs[i].Id) { case ItemId.Wood: return LessonTurn.Wood; case ItemId.Stone: return LessonTurn.Stone; case ItemId.PalmFiber: return LessonTurn.Fiber; case ItemId.Rope: return LessonTurn.Rope; }
            var a = f.Inv.Hands[0].Id; var b = f.Inv.Hands[1].Id;
            if (l == Lesson.Tool && (a == ItemId.Wood && b == ItemId.Stone || a == ItemId.Stone && b == ItemId.Wood)) return LessonTurn.Knock;
            if (l != Lesson.Raft) return LessonTurn.Start;
            if (InventoryOps.Count(f.Inv, ItemId.BuildersHammer) == 0) return LessonTurn.Lost;
            return a != ItemId.BuildersHammer && b != ItemId.BuildersHammer ? LessonTurn.Hold : f.GhostGood ? LessonTurn.Place : LessonTurn.Start;
        }

        bool Enough(Lesson l, in LessonFacts f) { int n = Count(l, f.Inv, asked); for (int i = 0; i < n; i++) if (!asked[i].Enough) return false; return n > 0; }
        void Needs(Lesson l, in LessonFacts f) { Card.Metres = l == Lesson.Walk ? MathF.Min(walked, WalkFor) : -1; Card.Goal = WalkFor; Card.NeedCount = l == Lesson.Raft && (s.Steps & Launched) != 0 ? 0 : Count(l, f.Inv, Card.Needs); }

        readonly LessonNeed[] asked = new LessonNeed[4];
        static readonly RecipeDef axe = Making(ItemId.StoneAxe), hammer = Making(ItemId.BuildersHammer), rope = Making(ItemId.Rope); static readonly Ingredient[] square = CellTable.Get(CellKind.LogFloat).Cost;
        static RecipeDef Making(ItemId id) { foreach (var r in RecipeTable.All) if (r.Output == id) return r; return null; }
        static int Of(Ingredient[] list, ItemId id) { int n = 0; foreach (var i in list) if (i.Id == id) n += i.Count; return n; }

        // The true prices, from the tables the server goes by.
        static int Count(Lesson l, Inventory inv, LessonNeed[] into)
        {
            int n = 0; bool tool = l == Lesson.Gather || l == Lesson.Tool, build = l == Lesson.Supplies || l == Lesson.Raft; if (!tool && !build && l != Lesson.Hammer) return 0;
            bool first = l == Lesson.Hammer || build && InventoryOps.Count(inv, ItemId.BuildersHammer) == 0;
            int Price(ItemId id) => tool ? Of(axe.Inputs, id) : (first ? Of(hammer.Inputs, id) : 0) + (build ? Of(square, id) : 0);
            void Put(ItemId id, int need) { if (need > 0) into[n++] = new LessonNeed { Id = id, Need = need, Have = Math.Min(need, InventoryOps.Count(inv, id)) }; }
            int ropes = Price(ItemId.Rope), short1 = Math.Max(0, ropes - InventoryOps.Count(inv, ItemId.Rope));
            Put(ItemId.Wood, Price(ItemId.Wood)); Put(ItemId.Stone, Price(ItemId.Stone)); Put(ItemId.PalmFiber, tool ? Price(ItemId.PalmFiber) : short1 * Of(rope.Inputs, ItemId.PalmFiber)); Put(ItemId.Rope, ropes); return n;
        }
    }
}
