using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>The shell on your wrist: three rings for health, food and water round the time of day, and a stopwatch the moment you are in the sea.</summary>
    public sealed class WristWatch
    {
        public const float Size = 0.060f;

        public void Draw(UiPainter p, UiDrawList list, in UiInput input, PlayerState me, float hour)
        {
            p.Begin(list, Size, Size, input);
            const float r = 0.0275f;
            bool hunted = me != null && me.HuntMeter > 0.01f && (me.Hunt == HuntPhase.Splash || me.Hunt == HuntPhase.Noticed || me.Hunt == HuntPhase.Closing || me.Hunt == HuntPhase.Swarm);
            p.Panel(0, 0, r * 2, r * 2, hunted ? UiTheme.Mix(UiTheme.SlateDeep, UiTheme.CoralDark, Math.Min(1, me.HuntMeter)) : UiTheme.SlateTop, r, 0.0012f, UiTheme.FrameDark, hunted ? 0u : UiTheme.SlateDeep);
            if (me == null) return;
            Need(p, 0.0258f, 0.0036f, me.Health, UiTheme.Coral);
            Need(p, 0.0214f, 0.0029f, me.Hunger, UiTheme.Gold);
            Need(p, 0.0177f, 0.0029f, me.Thirst, UiTheme.Water);
            const float d = 0.0012f;
            if (hunted)
            {
                float left = Math.Max(0, 1 - me.HuntMeter);
                p.Panel(0, 0, 0.0285f, 0.0285f, UiTheme.SlateDeep, 0.01425f, 0, 0, 0, 0, d);
                p.Ring(0, 0, 0.0142f, 0.0040f, left, left < 0.4f ? UiTheme.Coral : UiTheme.Gold, UiTheme.Alpha(UiTheme.CoralDark, 0.5f), d, UiState.Pulse);
                p.Icon(me.Hunt == HuntPhase.Swarm ? "icon_skull" : "icon_danger", 0, 0, 0.0165f, UiTheme.Bone, d * 2, 0, 0, UiState.Pulse);
            }
            else if (me.Bleeding > 0.05f && input.Time % 2 < 1) p.Icon("icon_health", 0, 0, 0.0185f, UiTheme.Coral, d, 0.7f, UiTheme.CoralDark, UiState.Pulse);
            else
            {
                int h = (int)hour % 24, m = (int)((hour - (int)hour) * 60) / 10 * 10; bool night = hour < 5.5f || hour > 19.5f;
                p.FitText(Time(h, m), 0, 0, UiTheme.Small, night ? UiTheme.Water : UiTheme.Bone, 0.0290f, UiFont.Bold, UiAlign.Centre, d, 0.0072f);
            }
        }

        static void Need(UiPainter p, float radius, float thick, float value, uint color)
        {
            bool low = value < 25;
            p.Ring(0, 0, radius, thick, value / 100, low ? UiTheme.Lighter(color, 0.15f) : color, UiTheme.Alpha(UiTheme.SlateDeep, 0.9f), 0.0004f, low ? UiState.Pulse : 0);
        }

        int shownFor = -1; string shown = "";
        string Time(int h, int m) { int k = h * 60 + m; if (k != shownFor) { shownFor = k; shown = h + ":" + m.ToString("00"); } return shown; }
    }

    /// <summary>One thing worth telling the player, shown on a card that folds out of the watch.</summary>
    public struct Card
    {
        public string Title, Text, Icon;
        public ItemId Item;
        public uint Color;
        public float Seconds;
        public int Group;           // a new card replaces a waiting or showing one of the same group; 0 = never
        public ushort Recipe;       // poke it to open the craft board there
        public bool Urgent;         // shows at once, whatever is up or waiting

        public static Card Died(DeathCause cause, float lasted) => new Card { Title = Who(cause), Text = "You lasted " + UiPainter.Clock(lasted) + ".", Icon = "icon_skull", Color = UiTheme.Coral, Seconds = 14, Group = 1 };

        static string Who(DeathCause c)
        {
            switch (c)
            {
                case DeathCause.Ripjaws: return "Ripjaws.";
                case DeathCause.Hookmaw: return "A Hookmaw.";
                case DeathCause.Leviathan: return "The Leviathan.";
                case DeathCause.Drowned: return "You drowned.";
                case DeathCause.Starved: return "Hunger.";
                case DeathCause.Thirst: return "Thirst.";
                case DeathCause.BledOut: return "You bled out.";
                case DeathCause.Explosion: return "Your own fault.";
                case DeathCause.FellOffTheMap: return "The deep.";
                case DeathCause.GaveUp: return "You gave up.";
                default: return "Something.";
            }
        }

        public static Card Learned(RecipeDef r)
        {
            string how = r.SmashA != ItemId.None ? "Clap " + ItemTable.Get(r.SmashA).Name + " and " + ItemTable.Get(r.SmashB).Name + " together." : r.Station != Station.None ? "Made at the " + UiTheme.NameOf(r.Station) + "." : "Made on the craft board.";
            return new Card { Title = ItemTable.Get(r.Output).Name, Text = "New! " + how, Item = r.Output, Color = UiTheme.Teal, Seconds = 5, Recipe = r.Id };
        }

        public static Card Made(RecipeDef r) => new Card { Title = ItemTable.Get(r.Output).Name + (r.OutputCount > 1 ? " x" + r.OutputCount : ""), Text = "Done. It is in your pack.", Item = r.Output, Color = UiTheme.Teal, Seconds = 3, Group = 2 };
        public static Card Refused(RejectReason why) => new Card { Title = "No.", Text = Reason(why), Icon = "icon_close", Color = UiTheme.Gold, Seconds = 2.5f, Group = 3 };
        public static Card Note(string title, string text, string icon = "icon_conch", float seconds = 6, int group = 4) => new Card { Title = title, Text = text, Icon = icon, Color = UiTheme.Teal, Seconds = seconds, Group = group };

        /// <summary>Cannot wait for its turn: something has you by the leg.</summary>
        public static Card Alarm(string title, string text, string icon = "icon_danger", float seconds = 4) => new Card { Title = title, Text = text, Icon = icon, Color = UiTheme.Coral, Seconds = seconds, Group = 1, Urgent = true };

        /// <summary>What somebody who has never played needs to know, one thing at a time.</summary>
        public static Card[] FirstSteps(bool headset) => new[]
        {
            Note("You washed ashore", headset ? "Walk on your hands: plant them and push the ground away." : "W A S D to move, the mouse to look around.", "icon_conch", 11, 0),
            Note("Pick things up", headset ? "Reach out and squeeze the grip. Take some wood and a stone." : "Click to grab. Take some wood and a stone.", "icon_hand", 11, 0),
            Note("Make a tool", headset ? "Wood in one hand, stone in the other. Knock them together." : "X knocks what you hold in both hands together.", "icon_tools", 11, 0),
            Note("Your pack", headset ? "Reach over a shoulder and squeeze the grip to open it." : "Tab opens it.", "icon_pack", 11, 0),
            Note("Fear the sea", "Something in there is always hungry. Stay on land or on wood.", "icon_danger", 11, 0)
        };

        /// <summary>Why the server, or the ghost, says no. Empty for None.</summary>
        public static string Reason(RejectReason r)
        {
            switch (r)
            {
                case RejectReason.None: return "";
                case RejectReason.TooFar: return "Too far away.";
                case RejectReason.MissingIngredients: return "You are short of something.";
                case RejectReason.NeedsStation: return "That needs a lit station.";
                case RejectReason.RecipeLocked: return "You do not know how yet.";
                case RejectReason.NoRoom: return "No room for that.";
                case RejectReason.WrongTool: return "Wrong tool for the job.";
                case RejectReason.BadPlacement: return "It does not fit there.";
                case RejectReason.NotConnected: return "It has to touch the raft.";
                case RejectReason.AlreadyTaken: return "Somebody was faster.";
                case RejectReason.NotAlive: return "You are dead.";
                case RejectReason.LimbMissing: return "You would need an arm for that.";
                case RejectReason.NeedsCell: return "That goes on a raft.";
                case RejectReason.QueueFull: return "Six things are waiting already.";
                case RejectReason.TooManyCells: return "Big enough. It would fall apart.";
                case RejectReason.Cooldown: return "Not so fast.";
                default: return "That did not work.";
            }
        }
    }

    /// <summary>Shows cards one after the other, newest news last, and never repeats itself.</summary>
    public sealed class WristCard
    {
        public const float Width = 0.206f, Height = 0.066f;
        const int Open = 1, MostWaiting = 6, MostLines = 5;
        readonly List<Card> waiting = new List<Card>();
        Card now; float until = -1; bool showing, fresh;

        public bool Showing => showing;
        public Card Current => now;

        public void Push(in Card c, float time)
        {
            if (c.Urgent) { now = c; until = time + c.Seconds; showing = fresh = true; return; }
            if (c.Group != 0)
            {
                if (showing && now.Group == c.Group) { now = c; until = time + c.Seconds; return; }
                for (int i = 0; i < waiting.Count; i++) if (waiting[i].Group == c.Group) { waiting[i] = c; return; }
            }
            if (waiting.Count >= MostWaiting) waiting.RemoveAt(0);
            waiting.Add(c);
        }

        public void Clear() { waiting.Clear(); showing = false; }

        /// <summary>Returns true when a new card came up, which is when to make a sound.</summary>
        public bool Tick(float time)
        {
            if (fresh) { fresh = false; return true; }
            if (showing && time < until - (waiting.Count > 0 ? now.Seconds * 0.4f : 0)) return false;
            showing = waiting.Count > 0;
            if (!showing) return false;
            now = waiting[0]; waiting.RemoveAt(0); until = time + now.Seconds;
            return true;
        }

        public void Draw(UiPainter p, UiDrawList list, in UiInput input)
        {
            // Two lines fit the usual card; a longer message gets a taller one, because a hint that ends in dots is no hint.
            float tx = -Width / 2 + 0.058f, tw = Width - 0.067f, more = showing ? Math.Max(0, p.Tall(now.Text, tw, UiTheme.Small, MostLines) - UiText.BlockHeight(UiTheme.Small, 2)) : 0, height = Height + more, top = height / 2;
            p.Begin(list, Width, height, input);
            if (!showing) return;
            p.Panel(0, 0, Width, height, UiTheme.SlateTop, 0.011f, 0.0014f, now.Color, UiTheme.SlateDeep, 0.35f);
            float x = -Width / 2 + 0.031f;
            if (now.Item != ItemId.None) p.Model(now.Item, x, 0, 0.042f, 0.010f, input.Time * 0.8f);
            else p.Icon(now.Icon, x, 0, 0.031f, now.Color);
            p.FitText(now.Title, tx, top - 0.0165f, 0.0135f, UiTheme.Bone, tw, UiFont.Title, UiAlign.Left, 0, 0.0095f);
            p.Paragraph(now.Text, tx, top - 0.0300f, tw, UiTheme.Small, UiTheme.Muted, MostLines);
            if (now.Recipe != 0) p.Target(Open, 0, 0, Width, height);
        }

        /// <summary>The recipe to show on the craft board, or 0.</summary>
        public ushort Poke(int action) => action == Open && showing ? now.Recipe : (ushort)0;
    }

    /// <summary>A small label that floats at whatever your hand is about to take.</summary>
    public static class ItemTag
    {
        public const float Height = 0.026f;

        public static void Draw(UiPainter p, UiDrawList list, string verb, string name, uint color)
        {
            float vw = p.Width(verb, UiTheme.Small, UiFont.Bold), nw = p.Width(name, UiTheme.Strong, UiFont.Title), gap = verb.Length > 0 && name.Length > 0 ? 0.006f : 0, w = vw + nw + gap + 0.020f;
            p.Begin(list, w, Height, default);
            p.Panel(0, 0, w, Height, UiTheme.Alpha(UiTheme.SlateDeep, 0.88f), Height / 2, 0.0010f, UiTheme.Alpha(color, 0.8f));
            p.Text(verb, -w / 2 + 0.010f, 0, UiTheme.Small, color, UiFont.Bold);
            p.Text(name, -w / 2 + 0.010f + vw + gap, 0, UiTheme.Strong, UiTheme.Bone, UiFont.Title);
        }
    }
}
