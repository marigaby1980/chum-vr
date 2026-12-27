using Chum.Presentation;
using Xunit;

public class PaceBookTests
{
    [Fact]
    public void It_remembers_the_worst_stretch_and_every_jolt()
    {
        var b = new PaceBook(); void Play(float seconds, float frame) { for (float t = 0; t < seconds; t += frame) b.Step(frame); }
        Play(5, 1 / 72f); Assert.Equal(0, b.Slowest); Play(40, 1 / 72f); Assert.InRange(b.Slowest, 71, 73); Assert.Equal(0, b.Jolts);
        Play(20, 1 / 50f); Play(60, 1 / 72f); Assert.InRange(b.Slowest, 49, 53); b.Step(0.12f); b.Step(4); b.Step(0.06f); Assert.Equal(2, b.Jolts); // four seconds: the headset lay on the table
    }
}
