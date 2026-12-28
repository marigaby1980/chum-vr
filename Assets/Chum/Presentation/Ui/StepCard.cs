using System;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What somebody who has never played is shown, in the order in which it becomes possible: whatever you pull off the beach lands in the pack, so the pack comes before the first tool.</summary>
    public enum Lesson : byte { Walk, Gather, Pack, Tool, Supplies, Hammer, Raft, Invite, Over }

    /// <summary>Where in the middle of a lesson the player is. It picks the words.</summary>
    public enum LessonTurn : byte { Start, Wood, Stone, Fiber, Rope, Knock, Lost, Hold, Place, Climb, Lan }

    public struct LessonNeed { public ItemId Id; public int Have, Need; public bool Enough => Have >= Need; }

    /// <summary>One of the first steps as the wrist card shows it. Whoever watches the player fills it in; it only knows how to look.</summary>
    public sealed class StepCard
    {
        public const int Count = 8;
        public const float Width = 0.236f;
        public bool Show;               // there is a lesson, and nothing more pressing
        public bool Call;               // come to where the eyes are; otherwise it waits at the watch
        public bool Done; public float DoneAt;
        public Lesson Lesson; public string Title = "", One = "", Two = "", Praise = "";
        public ItemId Item; public string Model, Icon;
        public float Metres = -1, Goal; // a distance instead of things; below 0 = none
        public readonly LessonNeed[] Needs = new LessonNeed[4]; public int NeedCount;

        bool Row => NeedCount > 0 || Metres >= 0;
        public float Height => Row ? 0.1170f : 0.0910f;

        public void Draw(UiPainter p, UiDrawList list, in UiInput input)
        {
            const float pad = 0.0115f, well = 0.0340f, left = -Width / 2 + pad, inner = Width - pad * 2, cap = 0.0094f; float top = Height / 2, since = Done ? input.Time - DoneAt : 0, flash = Done ? Math.Clamp(1 - since / 0.7f, 0, 1) : 0;
            p.Begin(list, Width, Height, input);
            p.Panel(0, 0, Width, Height, UiTheme.Lighter(UiTheme.SlateTop, flash * 0.35f), 0.0120f, Done ? 0.0022f : 0.0014f, UiTheme.Teal, UiTheme.SlateDeep, 0.3f + flash * 0.6f);

            float y = top - pad - well / 2, x = left + well / 2;
            p.Panel(x, y, well, well, UiTheme.SlotLit, 0.0075f, 0.0010f, UiTheme.SlotRim, UiTheme.Slot);
            if (Item != ItemId.None) p.Model(Item, x, y, well * 0.84f, 0.001f, UiPainter.Sway(input.Time)); else if (Model != null) p.Model(Model, x, y, well * 0.84f, 0.001f, UiPainter.Sway(input.Time)); else if (Icon != null) p.Icon(Icon, x, y, well * 0.70f, UiTheme.Bone);
            if (Done) { float tx = x + well / 2 - 0.0035f, ty = y + well / 2 - 0.0035f, size = 0.0175f * (1 + flash * 0.35f); p.Panel(tx, ty, size, size, UiTheme.Teal, size / 2, 0.0014f, UiTheme.SlateDeep, 0, 0, UiPainter.Print); p.Icon("icon_check", tx, ty, size * 0.68f, UiTheme.Ink, UiPainter.Print); }

            // The number under the title, not beside it: a title may be as long as the card.
            float tx0 = left + well + 0.0100f, room = inner - well - 0.0100f; bool over = Lesson == Lesson.Over;
            p.FitText(Title, tx0, over ? y : y + 0.0068f, 0.0140f, UiTheme.Bone, room, UiFont.Title, UiAlign.Left, 0, 0.0105f);
            if (!over) p.Text(UiPainter.Number((int)Lesson + 1) + " of " + UiPainter.Number(Count), tx0, y - 0.0098f, UiTheme.Small, UiTheme.Muted, UiFont.Bold);

            y = top - pad - well - 0.0130f; string first = Done ? Praise : One, second = Done ? "" : Two;
            p.FitText(first, left, y, cap, Done ? UiTheme.Teal : UiTheme.Bone, inner, Done ? UiFont.Bold : UiFont.Body); p.FitText(second, left, y - 0.0152f, cap, UiTheme.Bone, inner);
            if (!Row) return;
            y -= 0.0152f + 0.0225f;
            if (Metres >= 0)
            {
                string far = UiPainter.Number((int)Math.Min(Metres, Goal)) + " of " + UiPainter.Number((int)Goal) + " m"; float w = p.Width("6 of 6 m", UiTheme.Small, UiFont.Bold) + 0.0080f;
                p.Gauge(left + (inner - w) / 2, y, inner - w, 0.0105f, Goal > 0 ? Metres / Goal : 0, UiTheme.Teal); p.Text(far, left + inner, y, UiTheme.Small, UiTheme.Bone, UiFont.Bold, UiAlign.Right); return;
            }
            const float gap = 0.0040f, h = 0.0205f; float cw = Math.Min(0.0680f, (inner - gap * (NeedCount - 1)) / NeedCount);
            for (int i = 0; i < NeedCount; i++)
            {
                var n = Needs[i]; uint c = n.Enough ? UiTheme.Teal : UiTheme.Gold; float cx = left + i * (cw + gap);
                p.Panel(cx + cw / 2, y, cw, h, UiTheme.Mix(UiTheme.SlotTop, c, 0.10f), 0.0060f); p.Model(n.Id, cx + 0.0115f, y, 0.0175f);
                p.Text(n.Enough ? UiPainter.Number(n.Need) : UiPainter.Number(n.Have) + "/" + UiPainter.Number(n.Need), cx + 0.0240f, y, UiTheme.Small, n.Enough ? UiTheme.Teal : UiTheme.Bone, UiFont.Bold);
                if (n.Enough) p.Icon("icon_check", cx + cw - 0.0062f, y, 0.0085f, UiTheme.Teal);
            }
        }
    }

    /// <summary>The words of the first steps: two short lines about what the hands should do now.</summary>
    public static class LessonWords
    {
        public static void Say(StepCard c, Lesson lesson, LessonTurn turn, bool headset)
        {
            c.Lesson = lesson; c.Item = ItemId.None; c.Model = c.Icon = null;
            switch (lesson)
            {
                case Lesson.Walk: c.Icon = "icon_hand"; c.Praise = "Who needs feet.";
                    Put(headset ? "Walk on your hands" : "Take a walk", headset ? "Plant your palms on the sand" : "W A S D walks, the mouse looks.", headset ? "and push the ground behind you." : "Take a little stroll."); break;
                case Lesson.Gather: c.Item = ItemId.Wood; c.Praise = "Finders keepers.";
                    Put("Help yourself", headset ? "Squeeze the grip at Driftwood," : "Look at Driftwood, Loose Stones", headset ? "Loose Stones and a Fiber Bush." : "and a Fiber Bush, and click."); break;
                case Lesson.Pack: c.Icon = "icon_pack"; c.Praise = "Roomier than it looks.";
                    Put("Open your pack", headset ? "It is all in there. Reach over" : "It is all in there.", headset ? "your left shoulder and grip." : "Tab opens it."); break;
                case Lesson.Tool: c.Item = ItemId.StoneAxe; c.Praise = "Rock on a stick. Progress.";
                    if (Missing(turn)) break;
                    if (turn == LessonTurn.Knock) Put("Make a Stone Axe", headset ? "Now knock the two together," : "Tab puts the pack away, then", headset ? "hard, and not over the pack." : "X knocks the two together.");
                    else Put("Make a Stone Axe", headset ? "Pull Wood from the pack with one" : "In the pack, click the Wood", headset ? "hand and a Stone with the other." : "and right-click the Stone.");
                    break;
                case Lesson.Supplies: c.Model = "raft_log_float"; c.Praise = "Enough to drown on.";
                    c.Title = "What a raft takes"; if (!Missing(turn)) Put(c.Title, "You have it all.", ""); break;
                case Lesson.Hammer: c.Item = ItemId.BuildersHammer; c.Praise = "Now everything looks like a raft.";
                    c.Title = "Make a hammer"; if (Missing(turn)) break;
                    Put(c.Title, headset ? "Open the pack: Craft, Tools," : "C opens the craft page: Tools,", "Builder's Hammer, then Craft."); break;
                case Lesson.Raft: c.Model = "raft_log_float"; c.Praise = "It floats. So far.";
                    c.Title = "Build a raft"; if (Missing(turn)) break;
                    if (turn == LessonTurn.Lost) { c.Item = ItemId.BuildersHammer; c.Model = null; Put(c.Title, "Your hammer is gone. Make one:", "craft page, Tools."); }
                    else if (turn == LessonTurn.Hold) Put(c.Title, headset ? "Hammer in one hand, and your" : "Take the hammer: Tab, click it,", headset ? "other palm shows the plans." : "Tab again.");
                    else if (turn == LessonTurn.Place) Put(c.Title, "Green: it will float there.", headset ? "Pull the trigger." : "E puts it down.");
                    else if (turn == LessonTurn.Climb) Put(c.Title, "There it is. Get on before it", "drifts off without you.");
                    else Put(c.Title, headset ? "Go to the water's edge and point" : "Go to the water's edge and look", headset ? "the hammer at the shallows." : "at the shallows.");
                    break;
                case Lesson.Invite: c.Icon = "icon_host"; c.Praise = "More apes, more bait.";
                    if (turn == LessonTurn.Lan) Put("Bring your friends", (headset ? "Poke" : "Click") + " HOST on the camp board.", "Your own network can join then.");
                    else Put("Bring your friends", (headset ? "Poke" : "Click") + " HOST on the camp board", "and read out the room code."); break;
                default: c.Icon = "icon_check"; Put("That was all of it", "Everything else you will learn", "by being eaten."); break;
            }

            void Put(string title, string one, string two) { c.Title = title; c.One = one; c.Two = two; }

            // What is short comes first, whichever lesson it is short for.
            bool Missing(LessonTurn t)
            {
                if (lesson == Lesson.Tool) c.Title = "Make a Stone Axe";
                switch (t)
                {
                    case LessonTurn.Wood: if (c.Lesson == Lesson.Tool) Put(c.Title, "You need Wood for it.", "Pull at some Driftwood."); else Put(c.Title, "Wood: pull Driftwood, or swing", headset ? "the axe at a palm." : "the axe at a palm with F."); return true;
                    case LessonTurn.Stone: Put(c.Title, "You need a Stone as well.", "Loose Stones have plenty."); return true;
                    case LessonTurn.Fiber: Put(c.Title, lesson == Lesson.Tool ? "It takes 2 Palm Fiber as well." : "3 Palm Fiber make one Rope.", "Pull at a Fiber Bush."); return true;
                    case LessonTurn.Rope: Put(c.Title, headset ? "Rope: open the pack, poke Craft," : "Rope: C opens the craft page.", headset ? "then Parts, Rope and Craft." : "Parts, Rope, then Craft."); return true;
                    default: return false;
                }
            }
        }
    }
}
