using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;
using Chum.Game;
using Chum.Presentation;
using Xunit;

/// <summary>The decisions hands make, one at a time and without a world around them.</summary>
public sealed class HandLogicTests
{
    const float Dt = 1 / 72f; static readonly Quaternion Straight = Quaternion.Identity;
    static Inventory Bag(params (int slot, ItemId id, int n)[] items) { var i = new Inventory(); foreach (var (s, id, n) in items) i.Pack[s] = new ItemStack(id, n); return i; }

    [Fact]
    public void A_throw_leaves_with_the_speed_of_the_hand_even_when_it_opens_late()
    {
        var m = new HandMotion(); float t = 0; var p = new Vector3(0.2f, 1, 0);
        for (int i = 0; i < 20; i++, t += Dt) { p += new Vector3(0, 0.02f, 0.11f); m.Add(p, Straight, t); }
        for (int i = 0; i < 3; i++, t += Dt) { p += new Vector3(0, 0, 0.02f); m.Add(p, Straight, t); } // fingers are slower than arms
        Assert.InRange(m.Throw(out _).Length(), 8f, 11f); // a full throw gets a third on top
    }

    [Fact]
    public void A_swing_hits_once_and_a_gentle_wave_never()
    {
        var s = new SwingDetector(); float t = 0; int hits = 0;
        for (int i = 0; i < 40; i++, t += Dt) { float a = MathF.Min(1.5f, i * 0.12f); s.Step(new Vector3(0, 1, 0), new Vector3(0, 1 + 0.6f * MathF.Cos(a), 0.6f * MathF.Sin(a)), default, true, t, Dt); if (s.CanHit(t)) { hits++; s.Landed(t); } }
        Assert.Equal(1, hits); s.Forget(); hits = 0;
        for (int i = 0; i < 100; i++, t += Dt) { float a = MathF.Sin(i * 0.03f) * 0.5f; s.Step(new Vector3(0, 1, 0), new Vector3(0, 1 + 0.6f * MathF.Cos(a), 0.6f * MathF.Sin(a)), default, true, t, Dt); if (s.CanHit(t)) hits++; }
        Assert.Equal(0, hits);
    }

    [Fact]
    public void Clapping_smashes_and_handing_over_does_not()
    {
        int Claps(float speed) { var s = new SmashDetector(); int n = 0; float x = 0.4f, t = 0; for (int i = 0; i < 400; i++, t += Dt) { x = MathF.Max(0.03f, x - speed * Dt); if (s.Step(new Vector3(-x, 1, 0.4f), new Vector3(-x, 1.3f, 0.4f), new Vector3(x, 1, 0.4f), new Vector3(x, 1.3f, 0.4f), t, Dt)) n++; } return n; }
        Assert.Equal(1, Claps(1.2f)); Assert.Equal(0, Claps(0.25f));
    }

    [Theory]
    [InlineData(BodyZone.HipLeft), InlineData(BodyZone.HipRight), InlineData(BodyZone.Chest), InlineData(BodyZone.Sling), InlineData(BodyZone.Pack)]
    public void Holsters_stay_on_the_body_whichever_way_the_head_looks(BodyZone zone)
    {
        var head = new Vector3(3, 1.4f, -7);
        foreach (float yaw in new[] { 0f, 1.3f, -2.8f }) foreach (float pitch in new[] { 0f, 0.7f, -0.4f })
        {
            var look = Rot.Yaw(yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch); var at = BodyZones.Centre(zone, head, look); Assert.Equal(zone, BodyZones.At(at, head, look));
            Assert.InRange(Vector3.Distance(at, head), 0.1f, 0.75f);
        }
        Assert.Equal(BodyZone.None, BodyZones.At(head + new Vector3(0, -0.25f, 0.55f), head, Straight)); // where hands are when they work
    }

    [Fact]
    public void Shaking_is_shaking_and_waving_is_not()
    {
        float Shake(float hz, float reach) { var d = new ShakeDetector(); float sum = 0, t = 0; for (int i = 0; i < 144; i++, t += Dt) { var v = new Vector3(MathF.Cos(t * hz * 6.283f) * reach * hz * 6.283f, 0, 0); sum += d.Step(v, -v, t); } return sum; }
        Assert.True(Shake(4, 0.12f) > 0); Assert.Equal(0, Shake(0.6f, 0.15f));
    }

    [Fact]
    public void Moving_a_stack_shows_at_once_and_is_not_done_twice_when_the_server_agrees()
    {
        var world = new WorldState(); var truth = Bag((0, ItemId.Wood, 10)); truth.Version = 1; var p = new InventoryPredictor(); p.Refresh(truth, 0, world, 0);
        var move = ClientCommand.Move(SlotRef.OfPack(0), SlotRef.OfHand(Hand.Right), 4); p.Sent(1, move, world, 0); p.Refresh(truth, 0, world, 0);
        Assert.Equal(4, p.View.Hands[1].Count); Assert.Equal(6, p.View.Pack[0].Count); Assert.Equal(10, truth.Pack[0].Count);
        InventoryOps.Move(truth, move.From, move.To, 4, null, new List<ItemStack>()); truth.Version++; p.Refresh(truth, 1, world, 0.1f); Assert.Equal(4, p.View.Hands[1].Count); Assert.Equal(6, p.View.Pack[0].Count); Assert.Equal(0, p.Waiting);
        p.Sent(2, ClientCommand.Move(SlotRef.OfPack(0), SlotRef.OfHand(Hand.Left)), world, 1); p.Refresh(truth, 1, world, 1); Assert.Equal(6, p.View.Hands[0].Count); p.Refresh(truth, 1, world, 5); Assert.True(p.View.Hands[0].IsEmpty); // never answered
    }

    [Fact]
    public void Stowing_fills_piles_first_and_says_no_when_nothing_fits()
    {
        var inv = Bag((3, ItemId.Stone, InventoryOps.MaxStack(ItemId.Stone) - 2)); inv.Hands[0] = new ItemStack(ItemId.Stone, 5); var moves = new List<ClientCommand>(); Assert.True(InventoryPredictor.Stow(inv, Hand.Left, moves));
        foreach (var m in moves) InventoryOps.Move(inv, m.From, m.To, m.A, null, new List<ItemStack>()); Assert.True(inv.Hands[0].IsEmpty); Assert.Equal(InventoryOps.MaxStack(ItemId.Stone), inv.Pack[3].Count); Assert.Equal(3, inv.Pack[0].Count);
        for (int i = 0; i < inv.Pack.Length; i++) inv.Pack[i] = new ItemStack(ItemId.StoneAxe, 1); inv.Hands[0] = new ItemStack(ItemId.Wood, 1); moves.Clear(); Assert.False(InventoryPredictor.Stow(inv, Hand.Left, moves)); Assert.Empty(moves);
    }

    static Reach Me(Vector3 palm, WorldState w, Inventory inv) => new Reach { Head = palm + new Vector3(0.1f, 0.35f, -0.35f), HeadRotation = Straight, Palm = palm, Rotation = Straight, Player = 1, Inventory = inv };

    [Fact]
    public void A_spear_can_be_taken_anywhere_along_its_shaft_and_only_once()
    {
        var w = new WorldState(); var inv = new Inventory(); var at = new Vector3(300, 40, 300); var lying = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2); float reach = ItemTable.Get(ItemId.WoodenSpear).Reach;
        w.Items[5] = new WorldItemState { Id = 5, Stack = new ItemStack(ItemId.WoodenSpear, 1), Position = at, Rotation = lying }; var far = at + Vector3.Transform(Vector3.UnitY, lying) * reach * 0.9f;
        var t = GrabPicker.Pick(Me(far + new Vector3(0, 0.1f, 0), w, inv), w); Assert.Equal(GrabKind.Item, t.Kind); Assert.Equal(5, t.Id);
        var me = Me(far + new Vector3(0, 0.1f, 0), w, inv); me.Taken = new HashSet<int> { 5 }; Assert.Equal(GrabKind.None, GrabPicker.Pick(me, w).Kind);
        me = Me(at, w, inv); me.Palm = BodyZones.Centre(BodyZone.Pack, me.Head, me.HeadRotation); Assert.Equal(GrabKind.Pack, GrabPicker.Pick(me, w).Kind);
    }

    [Fact]
    public void One_flick_of_the_stick_is_one_turn()
    {
        var s = new PlayerSettings(); var t = new TurnControl(); float sum = 0; for (int i = 0; i < 50; i++) sum += t.Step(new Vector2(0.95f, 0.1f), s, Dt); Assert.Equal(s.SnapDegrees, sum); t.Step(default, s, Dt); Assert.Equal(-s.SnapDegrees, t.Step(new Vector2(-1, 0), s, Dt));
        s.Turn = TurnMode.Smooth; sum = 0; for (int i = 0; i < 72; i++) sum += t.Step(new Vector2(1, 0), s, Dt); Assert.InRange(sum, s.SmoothSpeed * 0.95f, s.SmoothSpeed * 1.05f);
    }

    [Fact]
    public void The_view_narrows_when_you_are_carried_and_not_when_you_carry_yourself()
    {
        float After(int setting, float carrier, float adrift, bool hands) { var b = new Blinkers(); float v = 0; for (int i = 0; i < 72; i++) v = b.Step(setting, carrier, adrift, hands, 0, false, Dt); return v; }
        Assert.Equal(0, After(2, 0, 6, true)); Assert.True(After(2, 0, 6, false) > 0.4f); Assert.True(After(2, 6, 0, false) > 0.3f); Assert.Equal(0, After(0, 6, 9, false)); Assert.Equal(0, After(2, 1, 1, false));
    }

    [Fact]
    public void Pulses_fade_and_the_strongest_one_is_felt()
    {
        var r = new Rumble(); r.Hit(0, 0.9f, 0.1f); r.Hit(2, 0.3f, 0.3f); var first = r.Step(Dt); Assert.InRange(first.X, 0.85f, 0.95f); Assert.InRange(first.Y, 0.25f, 0.35f); for (int i = 0; i < 40; i++) r.Step(Dt); Assert.Equal(Vector2.Zero, r.Step(Dt));
    }

    [Theory]
    [InlineData("192.168.1.9", true, "192.168.1.9", 27850), InlineData("192.168.1.9:9000", true, "192.168.1.9", 9000), InlineData("K7QX2P", false, "K7QX2P", 27850)]
    public void Room_codes_and_addresses_share_one_line(string text, bool address, string host, int port) { Assert.Equal(address, SessionDesk.LooksLikeAddress(text, out var h, out int p)); Assert.Equal(host, h); Assert.Equal(port, p); }

    [Fact]
    public void A_held_tool_points_out_of_the_thumb_side_like_the_animators_say()
    {
        var hand = Rot.Yaw(0.7f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.4f); foreach (bool left in new[] { true, false }) { Rot.InHand(left, new Vector3(1, 2, 3), hand, out var p, out var q); ApeHands.ItemPose(left, new Vector3(1, 2, 3), hand, out var p2, out var q2); Assert.True(Vector3.Distance(p, p2) < 1e-4f); Assert.True(MathF.Abs(Quaternion.Dot(q, q2)) > 0.9999f); }
    }

    sealed class Stick : ICreatureAnimator
    {
        public SkeletonDef Skeleton { get; } = new SkeletonDef { Names = new[] { "body", "tail" }, Parents = new[] { -1, 0 }, BindPosition = new[] { Vector3.Zero, new Vector3(0, 0, -2) }, BindRotation = new[] { Quaternion.Identity, Quaternion.Identity } };
        public Vector3 RootPosition => new Vector3(10, 0, 0); public Quaternion RootRotation => Quaternion.Identity; public float RootScale => 2; public CreatureLook Look => default;
        public BonePose[] Pose { get; } = { new BonePose { Rotation = Quaternion.Identity, Scale = 1 }, new BonePose { Position = new Vector3(1, 0, -2), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), Scale = 1 } };
    }

    [Fact]
    public void Blood_leaves_the_tail_where_the_tail_is_and_not_a_tail_that_is_gone()
    {
        var beast = new Stick(); var spot = new Vector3(0, 0, -2.5f); Assert.True(Vector3.Distance(new Vector3(11, 0, -4), Skinning.Carry(beast, spot)) < 1e-3f);
        beast.Pose[1].Scale = 0; Assert.True(Vector3.Distance(new Vector3(10, 0, -5), Skinning.Carry(beast, spot)) < 1e-3f);
    }
}
