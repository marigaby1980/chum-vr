using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Game;
using Chum.Presentation;
using Xunit;

/// <summary>Plays the first steps with the real recipes and prices, in order and out of it.</summary>
public sealed class FirstStepsTests
{
    PlayerSettings s = new PlayerSettings(); Inventory inv = new Inventory(); FirstSteps steps; LessonFacts f; readonly List<Lesson> learned = new List<Lesson>();
    public FirstStepsTests() { Join(); }
    void Join() { steps = new FirstSteps(s); f = new LessonFacts { Time = f.Time, Alive = true, Headset = true, Online = true, Inv = inv, OnFoot = true, Head = new Vector3(3, 1, -90) }; }
    StepCard Card => steps.Card;

    void Run(float seconds) { for (float t = 0; t < seconds; t += 0.05f) { f.Time += 0.05f; steps.Step(f); if (steps.Ticked) learned.Add(Card.Lesson); } }
    void Walk(float metres) { for (float d = 0; d < metres; d += 0.08f) { f.Head.X += 0.08f; Run(0.05f); } }
    void Take(ItemId id, int n) => Assert.Equal(0, InventoryOps.Add(inv, new ItemStack(id, n)));
    void Hold(ItemId left, ItemId right) { for (int h = 0; h < 2; h++) { var id = h == 0 ? left : right; Assert.Equal(0, InventoryOps.RemoveFrom(inv.Pack, id, 1)); inv.Hands[h] = new ItemStack(id, 1); } }
    void Craft(ItemId id, int times) { var r = RecipeTable.All.First(x => x.Output == id); for (int i = 0; i < times; i++) { Assert.True(CraftingRules.Pay(new WorldState(), inv, f.Head, r.Inputs, 1), "Cannot pay for " + id); Take(id, r.OutputCount); } }
    void Next(Lesson l) { Assert.True(Card.Done || Card.Lesson == l, "Still at " + Card.Lesson); Run(2.2f); Assert.Equal(l, Card.Lesson); Assert.False(Card.Done); Assert.True(Card.Show && Card.Call); }

    [Fact]
    public void One_after_the_other_each_by_doing_it()
    {
        Run(60); Assert.Equal(Lesson.Walk, Card.Lesson); Assert.Empty(learned); Walk(3); Assert.InRange(Card.Metres, 2, 4); Assert.Empty(learned); Walk(3.6f); Next(Lesson.Gather);
        // What is pulled lands in the pack, two at a time.
        Take(ItemId.Wood, 2); Take(ItemId.Stone, 2); Run(1); Assert.Equal(new[] { true, true, false }, Card.Needs.Take(Card.NeedCount).Select(n => n.Enough)); Take(ItemId.PalmFiber, 2); Run(0.1f); Next(Lesson.Pack);
        f.PackOpen = true; Run(0.1f); Next(Lesson.Tool); Assert.Contains("Pull Wood", Card.One); InventoryOps.RemoveFrom(inv.Pack, ItemId.Wood, 2); Run(0.1f); Assert.Equal("You need Wood for it.", Card.One); Take(ItemId.Wood, 2); Run(0.1f); Hold(ItemId.Wood, ItemId.Stone); Run(0.1f); Assert.Contains("knock", Card.One);
        Assert.Equal(ItemId.StoneAxe, CraftingRules.Smash(inv, null, out _)?.Output); f.PackOpen = false; Run(0.1f); Assert.True(Card.Done && Card.NeedCount == 3 && Card.Needs.Take(3).All(n => n.Enough)); Next(Lesson.Supplies);
        // One wood and one stone are left. The hammer and the first square together take 6, 1 and 3, and three ropes are nine fibers.
        Assert.Equal("Wood 1/6, Stone 1/1, PalmFiber 0/9, Rope 0/3", Needs()); Take(ItemId.Wood, 5); Run(0.1f); Assert.Contains("3 Palm Fiber", Card.One); Take(ItemId.PalmFiber, 10); Run(0.1f); Assert.Contains("Rope", Card.One); Craft(ItemId.Rope, 1); Run(0.1f); Assert.Equal("Wood 6/6, Stone 1/1, PalmFiber 6/6, Rope 1/3", Needs()); Craft(ItemId.Rope, 2); Run(0.1f); Next(Lesson.Hammer);
        Craft(ItemId.BuildersHammer, 1); Run(0.1f); Next(Lesson.Raft); Assert.Equal("Wood 4/4, Rope 2/2", Needs()); Assert.Contains("Hammer in one hand", Card.One);
        inv.Hands[1] = new ItemStack(ItemId.BuildersHammer); InventoryOps.RemoveFrom(inv.Pack, ItemId.BuildersHammer, 1); Run(0.1f); Assert.Contains("water's edge", Card.One); f.GhostGood = true; Run(0.1f); Assert.Contains("Green", Card.One);
        Assert.True(CraftingRules.Pay(new WorldState(), inv, f.Head, CellTable.Get(CellKind.LogFloat).Cost, 1)); Assert.True(steps.Built()); Assert.False(steps.Built()); f.GhostGood = false; Run(1); Assert.Contains("Get on", Card.One); f.Raft = 5; f.OnFoot = false; Run(0.1f); Next(Lesson.Invite);
        Assert.True(steps.On); f.WithFriends = true; Run(0.1f); Next(Lesson.Over); Assert.False(steps.On); Run(9); Assert.False(Card.Show); Assert.False(s.StepsOn);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => (Lesson)i), learned);
        Join(); Run(5); Assert.False(Card.Show); // and that was it for good
    }
    string Needs() => string.Join(", ", Card.Needs.Take(Card.NeedCount).Select(n => n.Id + " " + n.Have + "/" + n.Need));

    [Fact]
    public void What_is_done_early_is_ticked_off_without_a_word()
    {
        Run(1); f.PackOpen = true; Run(0.5f); f.PackOpen = false; Take(ItemId.BuildersHammer, 1); f.WithFriends = true; Run(3); Assert.Empty(learned); Assert.Equal(Lesson.Walk, Card.Lesson); // friends and a hammer, but never walked a step
        Walk(7); Next(Lesson.Supplies); Assert.Equal(new[] { Lesson.Walk }, learned); Assert.Equal("Wood 0/4, PalmFiber 0/6, Rope 0/2", Needs()); // the hammer is a tool, and it need not be paid for again
        steps.Built(); f.Raft = 2; Run(0.1f); Run(12); Assert.False(Card.Show); Assert.Single(learned); Assert.False(s.StepsOn); // somebody who builds a raft needs no list of what it is made of
    }

    [Fact]
    public void Somebody_who_only_knocks_things_together_gets_there_too()
    {
        Walk(7); Take(ItemId.Wood, 8); Take(ItemId.Stone, 2); Take(ItemId.PalmFiber, 11); Hold(ItemId.PalmFiber, ItemId.PalmFiber); Assert.Equal(ItemId.Rope, CraftingRules.Smash(inv, null, out _)?.Output); Hold2(); Assert.Equal(ItemId.BuildersHammer, CraftingRules.Smash(inv, null, out _)?.Output); Run(4.5f);
        Assert.Equal(Lesson.Pack, Card.Lesson); f.PackOpen = true; Run(4.5f); Assert.Equal(Lesson.Supplies, Card.Lesson); Assert.DoesNotContain(Lesson.Tool, learned);
        void Hold2() { for (int h = 0; h < 2; h++) if (!inv.Hands[h].IsEmpty) { Take(inv.Hands[h].Id, inv.Hands[h].Count); inv.Hands[h] = ItemStack.Empty; } Hold(ItemId.Wood, ItemId.Wood); }
    }

    [Fact]
    public void Lessons_are_never_in_the_way_and_death_takes_none_of_them()
    {
        Walk(7); Run(3); Assert.True(Card.Show); f.Busy = true; Run(0.05f); Assert.False(Card.Show); Take(ItemId.Wood, 1); Take(ItemId.Stone, 1); Take(ItemId.PalmFiber, 2); Run(4); Assert.False(Card.Show); Assert.Single(learned); f.Busy = false; Run(0.1f); Assert.True(Card.Show); Assert.Equal(Lesson.Pack, Card.Lesson);
        f.PackOpen = true; Run(3); f.PackOpen = false; Take(ItemId.StoneAxe, 1); Run(3); Assert.Equal(Lesson.Supplies, Card.Lesson); f.Alive = false; Run(5); Assert.False(Card.Show); inv = new Inventory(); f.Inv = inv; f.Alive = true; f.Head = new Vector3(0, 1, -80); Run(1); Assert.True(Card.Show && Card.Call); Assert.Equal(Lesson.Supplies, Card.Lesson); Assert.Equal("Wood 0/6, Stone 0/1, PalmFiber 0/9, Rope 0/3", Needs());
        // Leaving the game and coming back, and a hammer lost to the sea.
        s = PlayerSettings.Read(s.Write(), new PlayerSettings()); Join(); Run(1); Assert.Equal(Lesson.Supplies, Card.Lesson); s.Steps |= 1 << (int)Lesson.Supplies | 1 << (int)Lesson.Hammer; Join(); Take(ItemId.Wood, 6); Take(ItemId.Stone, 1); Take(ItemId.Rope, 3); Run(1); Assert.Equal(Lesson.Raft, Card.Lesson); Assert.Contains("hammer is gone", Card.One);
        var old = PlayerSettings.Read("name=Banjo\nwelcomed=1\n", new PlayerSettings()); Assert.True(old.StepsOn && old.Steps == 0 && old.Name == "Banjo"); // whoever only saw the five cards run by has learned nothing yet
    }

    [Fact]
    public void They_say_their_piece_come_back_when_you_are_stuck_and_swaying_is_no_walk()
    {
        Run(1); Assert.True(Card.Call); Run(9); Assert.True(Card.Show); Assert.False(Card.Call); bool again = false; for (int i = 0; i < 40; i++) { Run(1); again |= Card.Call; } Assert.True(again);
        for (int i = 0; i < 2000; i++) { f.Head = new Vector3(3 + 0.3f * MathF.Sin(i * 0.1f), 1, -90); Run(0.05f); } Assert.InRange(Card.Metres, 0, 1.2f); f.Head.X += 40; Run(1); Assert.InRange(Card.Metres, 0, 1.2f); f.OnFoot = false; Walk(9); Assert.Empty(learned); f.OnFoot = true;
        Walk(7); Run(15); Assert.Equal(Lesson.Gather, Card.Lesson); Assert.False(Card.Call); Take(ItemId.Wood, 2); Run(0.2f); Assert.True(Card.Call); Run(3); Assert.False(Card.Call);
        for (int i = 0; i < 600; i++) Run(0.5f); Assert.True(Card.Show);
    }

    [Fact]
    public void A_key_on_the_camp_board_ends_them_or_starts_them_over()
    {
        var board = new SessionBoard(s); var view = new SessionView(); board.Go(SessionBoard.Page.HowTo); Walk(7); Run(3); Assert.Equal(Lesson.Gather, Card.Lesson);
        Assert.Equal(SessionAsk.Settings, board.Poke(14, view).Ask); Run(1); Assert.False(Card.Show || s.StepsOn); board.Poke(14, view); Run(1); Assert.True(Card.Show); Assert.Equal(Lesson.Walk, Card.Lesson); Assert.InRange(Card.Metres, 0, 0.5f);
    }
}
