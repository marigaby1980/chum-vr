using System;
using Chum.Presentation;
using Xunit;

public class FrameBudgetTests
{
    const float Pace = 1f / 72;

    /// <summary>A headset whose graphics chip needs so many milliseconds for the sharpest picture, and less for a softer one. A late picture waits for the next turn.</summary>
    static (float Late, int Level, int Changes) Play(FrameBudget b, float seconds, float chip, float brain = 0.006f, bool tells = true, Func<float, float> extra = null)
    {
        float t = 0; int late = 0, frames = 0, changes = 0; float[] cost = { 1, 0.80f, 0.64f, 0.48f };
        while (t < seconds)
        {
            float gpu = chip * cost[b.Level], needs = MathF.Max(gpu, brain) + (extra?.Invoke(t) ?? 0), frame = MathF.Max(1, MathF.Ceiling(needs / Pace - 0.02f)) * Pace;
            if (t > seconds - 20) { frames++; if (frame > Pace * 1.4f) late++; }
            t += frame; if (b.Step(frame, tells ? gpu : 0)) changes++;
        }
        return ((float)late / frames, b.Level, changes);
    }

    [Fact] public void A_fast_headset_keeps_the_sharpest_picture() => Assert.Equal((0f, 0, 0), Play(new FrameBudget(Pace, 0), 120, 0.010f));

    [Theory, InlineData(0.016f, 1, true), InlineData(0.020f, 2, true), InlineData(0.027f, 3, true), InlineData(0.020f, 2, false)]
    public void A_slow_one_gives_way_until_every_picture_is_on_time(float chip, int level, bool tells)
    {
        var b = new FrameBudget(Pace, 0); var (late, now, _) = Play(b, 60, chip, tells: tells); Assert.True(late < 0.05f, late * 100 + " % late"); Assert.InRange(now, level - 1, level);
        // It keeps trying the sharper picture, but less and less often.
        var (_, _, changes) = Play(b, 1800, chip, tells: tells); Assert.InRange(changes, 0, 24);
    }

    [Fact] public void A_slow_brain_does_not_cost_sharpness() => Assert.Equal(0, Play(new FrameBudget(Pace, 0), 60, 0.008f, brain: 0.020f).Level);
    [Fact] public void A_hitch_now_and_then_changes_nothing() => Assert.Equal(0, Play(new FrameBudget(Pace, 0), 120, 0.010f, extra: t => t % 3 < 0.014f ? 0.05f : 0).Changes);
    [Fact] public void Sharpness_comes_back_after_a_storm() { var b = new FrameBudget(Pace, 0); Play(b, 30, 0.020f); Assert.True(b.Level > 0); Assert.Equal(0, Play(b, 300, 0.009f).Level); }
    [Fact] public void It_never_leaves_its_steps() { var b = new FrameBudget(Pace, 9); Assert.Equal(FrameBudget.Softest, b.Level); Play(b, 60, 0.090f); Assert.Equal(FrameBudget.Softest, b.Level); }
}
