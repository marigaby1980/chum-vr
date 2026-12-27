using System;
using System.Numerics;
using System.Threading;
using Chum.Core;
using Chum.Presentation;
using Xunit;

public class WorldLookAsideTests
{
    /// <summary>In the headset the colours of the sky come from another core. They have to be the same colours, all day and in a gathering storm.</summary>
    [Fact]
    public void The_sky_worked_out_on_another_core_is_the_same_sky()
    {
        var here = new WorldLook(false); var there = new WorldLook(false) { Aside = true }; var w = new WorldState(); double now = 0; float worst = 0; int first = there.SkyVersion;
        for (float hour = 5; hour < 19.5f; hour += hour is > 7.4f and < 16.5f ? 9.3f : 0.12f) // dawn and dusk, when it changes most
        {
            w.Hour = hour; w.Storm01 = Math.Clamp((hour - 17) / 3, 0, 1) * 0.6f;
            for (int i = 0; i < 100; i++) here.Update(w, now += 0.02, Vector3.Zero, Array.Empty<BloodCloud>(), 0); // the table is done twice over
            // Until nothing changes any more, however long the other cores are busy with something else.
            var patience = System.Diagnostics.Stopwatch.StartNew(); int still = 0;
            while (still < 5) { int before = there.SkyVersion; there.Update(w, now += 0.02, Vector3.Zero, Array.Empty<BloodCloud>(), 0); if (there.Busy) Thread.Sleep(1); still = there.SkyVersion == before && !there.Busy ? still + 1 : 0; Assert.True(patience.Elapsed.TotalSeconds < 30, "the other core never finished"); }
            for (int k = 0; k < here.SkyPixels.Length; k++) { var a = here.SkyPixels[k]; worst = MathF.Max(worst, (a - there.SkyPixels[k]).Length() / (0.05f + a.Length())); }
        }
        Assert.True(there.SkyVersion > first + 20, "the sky never changed"); Assert.True(worst < 0.06f, $"the two skies differ by {worst:P1}");
    }

    /// <summary>A day passes in 18 minutes. Doing the whole sky and all clouds in one frame, as it once did every nine seconds, is a jolt in a headset.</summary>
    [Fact]
    public void A_whole_day_passes_without_a_jolt()
    {
        var look = new WorldLook(false) { Aside = true }; var w = new WorldState { Hour = 6 }; for (int i = 0; i < 72 * 60 * 18; i++) { w.Hour = (6 + i * 24f / (72 * 60 * 18)) % 24; look.Update(w, i / 72.0, Vector3.Zero, Array.Empty<BloodCloud>(), 0); }
        Assert.Equal(1, look.CloudVersion); w.Hour = 15; look.Update(w, 1100, Vector3.Zero, Array.Empty<BloodCloud>(), 0); Assert.Equal(2, look.CloudVersion); // but a leap in time shows at once
    }
}
