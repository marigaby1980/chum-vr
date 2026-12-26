using System;
using Chum.Core;
using Xunit;

public class OceanWavesTests
{
    [Fact]
    public void HeightAtADisplacedPointMatchesTheParticleThatMovedThere()
    {
        // The shader moves vertices with Displace; physics asks Height. They must describe the same surface.
        for (int i = 0; i < 200; i++)
        {
            float x = 300 + i * 1.7f, z = -240 + i * 2.3f; double t = 1000 + i * 0.37; float storm = (i % 5) / 4f;
            float shore = OceanWaves.ShoreFactor(-WorldGen.Height(x, z));
            var d = OceanWaves.Displace(x, z, t, storm, shore);
            Assert.InRange(OceanWaves.Height(x + d.X, z + d.Z, t, storm) - d.Y, -0.12f, 0.12f);
        }
    }

    [Fact]
    public void PhaseStaysSmoothAfterDaysOfPlay()
    {
        double t = 6 * 86400; float dt = 1 / 72f;
        float a = OceanWaves.Height(400, 0, t, 0), b = OceanWaves.Height(400, 0, t + dt, 0);
        Assert.InRange(MathF.Abs(a - b), 0, 0.03f);
    }
}
