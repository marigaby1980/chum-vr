using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>One value every shader can read. Data has one entry unless the shader declares an array.</summary>
    public sealed class ShaderValue
    {
        public readonly string Name;
        public readonly Vector4[] Data;
        public readonly bool IsArray;
        public ShaderValue(string name, int count) { Name = name; Data = new Vector4[Math.Max(1, count)]; IsArray = count > 0; }
    }

    /// <summary>
    /// Turns the state of the world into light: where the sun stands, what colour everything is, how the sea moves, what glows.
    /// Unity pushes <see cref="Values"/> as global shader properties every frame and the preview renderer uploads the very same
    /// numbers, so a screenshot and the game cannot drift apart. Allocation-free after construction.
    /// </summary>
    public sealed class WorldLook
    {
        const float Deg = MathF.PI / 180;

        /// <summary>Directional light for shadows and direct light: the sun by day, the moon by night.</summary>
        public Vector3 LightDirection { get; private set; } = Vector3.UnitY;
        public Vector3 LightColor { get; private set; }
        public Vector3 SunDirection { get; private set; }
        public Vector3 MoonDirection { get; private set; }
        /// <summary>0 by day, 1 in full night.</summary>
        public float Night01 { get; private set; }
        /// <summary>Colour for the sky texture, laid out like Atmosphere.Radiance. Upload when SkyVersion changes.</summary>
        public readonly Vector4[] SkyPixels = new Vector4[Atmosphere.Width * Atmosphere.Height];
        public int SkyVersion { get; private set; }
        /// <summary>Changes when the clouds should be drawn again.</summary>
        public int CloudVersion { get; private set; }

        public readonly SceneLights Lights = new SceneLights();
        public readonly List<ShaderValue> Values = new List<ShaderValue>();

        Atmosphere air = new Atmosphere(), next; Task working;

        /// <summary>The colours of the sky are worked out on another core of the headset. Off, it is done a row per frame, which tests and pictures can repeat exactly.</summary>
        public bool Aside;
        /// <summary>The other core is at it.</summary>
        public bool Busy => working != null;
        readonly bool desktop;
        float lutElevation = -10; int nextRow = Atmosphere.Height; float lutPending;
        float lookHour = -1, lookStorm = -1;

        readonly ShaderValue time, sky, sun, disc, sh, haze, waveDir, waveShape, absorb, glow, fade, eye, map, wind, lightPos, lightColor, lightCount, blood, bloodInk, bloodCount, cloudLight, cloudShape, flash, ripple, night, swell, swellCount;

        public WorldLook(bool desktop)
        {
            this.desktop = desktop;
            time = Value("_ChumTime"); sky = Value("_ChumSky"); sun = Value("_ChumSun"); disc = Value("_ChumDisc"); sh = Value("_ChumSH", 7); haze = Value("_ChumHaze");
            waveDir = Value("_ChumWaveDir", OceanWaves.Count); waveShape = Value("_ChumWaveShape", OceanWaves.Count); swell = Value("_ChumSwell", Swell.Most); swellCount = Value("_ChumSwellCount");
            absorb = Value("_ChumWaterAbsorb"); glow = Value("_ChumWaterGlow"); fade = Value("_ChumWaterFade"); eye = Value("_ChumEye"); map = Value("_ChumMap"); wind = Value("_ChumWind");
            lightPos = Value("_ChumLightPos", SceneLights.Max); lightColor = Value("_ChumLightColor", SceneLights.Max); lightCount = Value("_ChumLightCount");
            blood = Value("_ChumBlood", MaxClouds); bloodInk = Value("_ChumBloodInk", MaxClouds); bloodCount = Value("_ChumBloodCount");
            cloudLight = Value("_ChumCloudLight"); cloudShape = Value("_ChumCloudShape"); flash = Value("_ChumFlash"); ripple = Value("_ChumRipple"); night = Value("_ChumNight");
            map.Data[0] = new Vector4(1 / (2 * WorldMap.Extent), WorldMap.Texel, WorldMap.Extent, 0);
            Lights.Finish(Vector3.Zero);
        }

        ShaderValue Value(string name, int count = 0) { var v = new ShaderValue(name, count); Values.Add(v); return v; }

        public const int MaxClouds = 16;

        // ------------------------------------------------------------------ the heavens

        /// <summary>Hours of sunrise and sunset.</summary>
        public const float Dawn = 5.7f, Dusk = 19.3f;

        static Vector3 Arc(float turn, float tilt) => new Vector3(MathF.Cos(turn), MathF.Sin(turn) * MathF.Cos(tilt), -MathF.Sin(turn) * MathF.Sin(tilt));

        /// <summary>0 at sunrise, pi at sunset, on round to 2 pi.</summary>
        static float Turn(float hour)
        {
            float past = hour - Dawn; if (past < 0) past += 24;
            const float day = Dusk - Dawn;
            return past < day ? MathF.PI * past / day : MathF.PI + MathF.PI * (past - day) / (24 - day);
        }

        /// <summary>Rises in the east (+X), stands in the south over the lagoon at noon, sets in the west.</summary>
        public static Vector3 SunAt(float hour) => Arc(Turn(hour), 28 * Deg);
        public static Vector3 MoonAt(float hour) => Arc(Turn(hour) + MathF.PI, 42 * Deg);

        /// <summary>Lightning is a function of server time, so everybody sees the same bolt. Returns brightness 0..1.</summary>
        public static float Lightning(double time, float storm01, out Vector3 direction)
        {
            const double slot = 3.5;
            int n = (int)Math.Floor(time / slot); double at = Noise.Hash01(n, 3, 77) * (slot - 0.9), t = time - n * slot - at;
            double a = Noise.Hash01(n, 5, 77) * 2 * Math.PI;
            direction = Vector3.Normalize(new Vector3((float)Math.Cos(a), 0.22f, (float)Math.Sin(a)));
            if (storm01 < 0.5f || t < 0 || t > 0.8 || Noise.Hash01(n, 9, 77) > (storm01 - 0.4) * 0.9) return 0;
            // Two or three return strokes, each gone in a few frames.
            double b = Math.Exp(-t * 16) + (t > 0.13 ? 0.8 * Math.Exp(-(t - 0.13) * 13) : 0) + (t > 0.34 ? 0.5 * Math.Exp(-(t - 0.34) * 9) : 0);
            return (float)Math.Min(1, b);
        }

        static float Smooth(float from, float to, float v) { float t = Math.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>The eye adapts: real twilight is thousands of times darker than noon, but a player has to see it.</summary>
        static float Adapt(float elevationDeg)
        {
            float e = elevationDeg;
            if (e > 25) return 1;
            if (e > 8) return Lerp(1.45f, 1, (e - 8) / 17);
            if (e > 0) return Lerp(2.7f, 1.45f, e / 8);
            if (e > -6) return Lerp(9f, 2.7f, (e + 6) / 6);
            return Lerp(26f, 9f, Math.Clamp((e + 12) / 6, 0, 1));
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        const float SunPower = 3.4f, MoonPower = 0.30f, SkyBoost = 1.55f;

        // ------------------------------------------------------------------ every frame

        /// <summary>Lights must have been offered through <see cref="Lights"/> since the last call; this closes the list.</summary>
        public void Update(WorldState world, double now, Vector3 eyePosition, BloodCloud[] clouds, int cloudCount)
        {
            float hour = world.Hour, storm = Math.Clamp(world.Storm01, 0, 1);
            Heavens(hour, storm);
            Sea(world, now, eyePosition, storm);
            AddWorldLights(world, now);
            Lights.Finish(eyePosition);
            Array.Copy(Lights.Position, lightPos.Data, SceneLights.Max); Array.Copy(Lights.Color, lightColor.Data, SceneLights.Max);
            lightCount.Data[0] = new Vector4(Lights.Count, 0, 0, 0);

            float bolt = Lightning(now, storm, out var from);
            flash.Data[0] = new Vector4(from, bolt);

            time.Data[0] = new Vector4((float)(now % 4096), hour, storm, Night01);
            float heading = world.WindHeading;
            wind.Data[0] = new Vector4(MathF.Sin(heading), MathF.Cos(heading), world.WindSpeed, Math.Clamp(world.WindSpeed / 16f, 0.12f, 1.2f));
            Spilled(clouds, cloudCount, eyePosition);
        }

        void Heavens(float hour, float storm)
        {
            SunDirection = SunAt(hour); MoonDirection = MoonAt(hour);
            float elevation = MathF.Asin(Math.Clamp(SunDirection.Y, -1, 1)), deg = elevation / Deg;
            bool bySun = deg > -11;
            Night01 = 1 - Smooth(-11, -2, deg);
            var body = bySun ? SunDirection : MoonDirection;
            float bodyElevation = MathF.Asin(Math.Clamp(body.Y, -1, 1));
            float adapt = Adapt(deg);
            // Both hand over in the dark: neither is worth seeing when they swap.
            float power = bySun ? SunPower * adapt * Smooth(-11, -7, deg) : MoonPower * Smooth(-10, -16, deg) * Smooth(-2, 12, bodyElevation / Deg);

            var through = Atmosphere.Transmittance(0.02f, MathF.Sin(bodyElevation));
            float clear = 1 - 0.93f * Smooth(0.15f, 0.8f, storm);
            var tint = bySun ? Vector3.One : new Vector3(0.62f, 0.80f, 1.12f);
            LightDirection = body;
            // The last light of the day is redder in memory than it is in physics.
            var direct = power * tint * through * clear;
            if (bySun) direct *= Vector3.Lerp(new Vector3(1.25f, 0.92f, 0.78f), Vector3.One, Smooth(0, 16, deg));
            LightColor = direct;

            // The clouds first: what they are lit by goes into the ambient light below.
            var aloft = power * tint * Atmosphere.Transmittance(2.2f, MathF.Sin(bodyElevation) + 0.012f);
            if (bySun) aloft *= Vector3.Lerp(new Vector3(1.35f, 0.88f, 0.80f), Vector3.One, Smooth(1, 18, deg));
            cloudLight.Data[0] = new Vector4(aloft * (1 - 0.86f * Smooth(0.2f, 0.9f, storm)), 0);
            cloudShape.Data[0] = new Vector4(0.42f + 0.5f * Smooth(0.05f, 0.75f, storm), 1 + 1.6f * storm, storm, 0);

            // The table is refreshed bit by bit while the sun creeps along. All at once, clouds included, is a jolt everybody feels, so that is only for a
            // leap in time or weather: the first frame, joining a game. Sun and moon hand over in the dark, where a table a little behind does no harm.
            float since = MathF.Abs(hour - lookHour); bool jump = lookHour < 0 || MathF.Min(since, 24 - since) > 0.2f || MathF.Abs(storm - lookStorm) > 0.1f || !Aside && MathF.Abs(bodyElevation - lutElevation) > 2.5f * Deg; lookHour = hour;
            if (jump) { air.Compute(bodyElevation); lutElevation = bodyElevation; nextRow = Atmosphere.Height; Colour(power, tint, storm, deg); CloudVersion++; }
            else if (Aside)
            {
                if (working == null && (MathF.Abs(bodyElevation - lutElevation) > 0.12f * Deg || MathF.Abs(storm - lookStorm) > 0.01f))
                {
                    next ??= new Atmosphere(); lutPending = bodyElevation; float at = bodyElevation; var into = next; working = Task.Run(() => into.Compute(at));
                }
                else if (working != null && working.IsCompleted)
                {
                    bool good = working.Status == TaskStatus.RanToCompletion && MathF.Abs(bodyElevation - lutPending) < 2.5f * Deg; working = null;
                    if (good) { (air, next) = (next, air); lutElevation = lutPending; Colour(power, tint, storm, deg); }
                }
            }
            else if (nextRow < Atmosphere.Height) { air.Compute(lutPending, nextRow, nextRow + 1); if (++nextRow == Atmosphere.Height) { lutElevation = lutPending; Colour(power, tint, storm, deg); } }
            else if (MathF.Abs(bodyElevation - lutElevation) > 0.12f * Deg || MathF.Abs(storm - lookStorm) > 0.01f) { nextRow = 0; lutPending = bodyElevation; }
            if (jump) lookStorm = storm;

            float flat = MathF.Max(1e-4f, MathF.Sqrt(body.X * body.X + body.Z * body.Z));
            sky.Data[0] = new Vector4(body.X / flat, body.Z / flat, bodyElevation, bySun ? 0 : 1);
            map.Data[0].W = 0.68f * (1 - Smooth(7 * Deg, 32 * Deg, bodyElevation)) * (1 - Smooth(0.2f, 0.7f, storm));
            sun.Data[0] = new Vector4(SunDirection, 0);
            // Brightness of the discs themselves; the sun's is kept low enough that bloom stays a halo and not a flood.
            disc.Data[0] = new Vector4(direct * (bySun ? 24f : 1f), bySun ? 0 : 1);
            night.Data[0] = new Vector4(MoonDirection, Night01 * (1 - 0.95f * Smooth(0.1f, 0.6f, storm)));

            float thick = 1 + 9 * storm * storm;
            haze.Data[0] = new Vector4(0.00033f * thick, 1 / 420f, 0.012f, 0.97f);
        }

        /// <summary>Finish the raw sky: brightness, artistic push, storm, night floor. Then ambient light from the result.</summary>
        void Colour(float power, Vector3 tint, float storm, float sunDeg)
        {
            lookStorm = storm;
            float grey = Smooth(0.1f, 0.85f, storm), low = 1 - Smooth(2, 20, MathF.Abs(sunDeg + 1)), dark = Night01;
            float scale = power * MathF.PI * SkyBoost;
            var mean = Vector3.Zero;
            for (int x = 0; x < Atmosphere.Width; x += 4) for (int y = 0; y < Atmosphere.Height; y += 6) mean += air.Radiance[y * Atmosphere.Width + x];
            mean *= scale / (16 * 8);
            float lum = Vector3.Dot(mean, new Vector3(0.21f, 0.72f, 0.07f));
            for (int y = 0; y < Atmosphere.Height; y++)
            {
                float v = y / (float)(Atmosphere.Height - 1), up = v * v;
                // Moonlit nights are never black: a blue floor, lighter towards the sea.
                var floor = Vector3.Lerp(new Vector3(0.020f, 0.034f, 0.058f), new Vector3(0.0045f, 0.0095f, 0.024f), MathF.Sqrt(up)) * (dark * (1 - 0.45f * grey));
                var slate = Vector3.Lerp(new Vector3(0.62f, 0.68f, 0.72f), new Vector3(0.30f, 0.345f, 0.385f), Smooth(0, 0.35f, up)) * (lum * 0.72f + 0.012f * dark);
                for (int x = 0; x < Atmosphere.Width; x++)
                {
                    var c = air.Radiance[y * Atmosphere.Width + x] * scale * Vector3.Lerp(tint, Vector3.One, 0.3f);
                    float l = Vector3.Dot(c, new Vector3(0.21f, 0.72f, 0.07f));
                    // Dusk pushed towards coral and amber: more saturation, and warmth low down.
                    c = Vector3.Max(Vector3.Zero, new Vector3(l) + (c - new Vector3(l)) * (1.08f + 0.30f * low));
                    float near = 1 - Smooth(0, 0.16f, up);
                    c *= Vector3.Lerp(Vector3.One, new Vector3(1.22f, 0.94f, 0.86f), low * near);
                    c = Vector3.Lerp(c, slate, grey) + floor;
                    SkyPixels[y * Atmosphere.Width + x] = new Vector4(c, 1);
                }
            }
            SkyVersion++;
            Ambient(storm);
        }

        /// <summary>Second-order spherical harmonics of everything around a point except the sun, in Unity's layout (irradiance over pi).</summary>
        void Ambient(float storm)
        {
            Span<Vector3> l = stackalloc Vector3[9]; l.Clear();
            var body = LightDirection; float bearing = MathF.Atan2(body.X, body.Z);
            const int rows = 16, around = 24; float weight = 4 * MathF.PI / (rows * around), cover = cloudShape.Data[0].X;
            var lit = new Vector3(cloudLight.Data[0].X, cloudLight.Data[0].Y, cloudLight.Data[0].Z);
            // First pass: how bright the sky is overall, for the light bounced back up by sand and sea.
            var dome = Vector3.Zero;
            for (int y = rows / 2; y < rows; y++)
                for (int x = 0; x < around; x++) { float s = -1 + (y + 0.5f) * 2 / rows; dome += Radiance(s, x * 2 * MathF.PI / around, bearing) * s; }
            dome *= weight; // irradiance on the ground
            var ground = (dome / MathF.PI + LightColor * MathF.Max(0, body.Y)) * new Vector3(0.27f, 0.27f, 0.23f);
            // Against a low sun everything would be a black shape: the eye remembers a cool light from the other half of the sky.
            float low = Night01 < 1 ? 1 - Smooth(6, 24, MathF.Abs(MathF.Asin(Math.Clamp(SunDirection.Y, -1, 1)) / Deg)) : 0; low *= 1 - storm; var side = Vector3.Normalize(new Vector3(body.X, 0.001f, body.Z));
            var cool = new Vector3(0.52f, 0.74f, 1.22f) * (Vector3.Dot(dome, new Vector3(0.21f, 0.72f, 0.07f)) / MathF.PI * 1.35f * low);
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < around; x++)
                {
                    float s = -1 + (y + 0.5f) * 2 / rows, c = MathF.Sqrt(1 - s * s), a = x * 2 * MathF.PI / around;
                    float dx = MathF.Sin(a) * c, dy = s, dz = MathF.Cos(a) * c;
                    Vector3 r = s < 0 ? ground : Vector3.Lerp(Radiance(s, a, bearing), lit * 0.30f + dome * 0.32f, cover * 0.62f);
                    r += cool * MathF.Max(0, 0.45f - 0.75f * (dx * side.X + dz * side.Z)) * (s < 0 ? 0.6f : 1);
                    r *= weight;
                    l[0] += r * 0.282095f; l[1] += r * (0.488603f * dy); l[2] += r * (0.488603f * dz); l[3] += r * (0.488603f * dx);
                    l[4] += r * (1.092548f * dx * dy); l[5] += r * (1.092548f * dy * dz); l[6] += r * (0.315392f * (3 * dz * dz - 1)); l[7] += r * (1.092548f * dx * dz); l[8] += r * (0.546274f * (dx * dx - dy * dy));
                }
            var d = sh.Data;
            d[0] = Linear(l, 0); d[1] = Linear(l, 1); d[2] = Linear(l, 2);
            d[3] = Quadratic(l, 0); d[4] = Quadratic(l, 1); d[5] = Quadratic(l, 2);
            d[6] = new Vector4(l[8] * 0.1365685f, 1);
        }

        static float Channel(Vector3 v, int c) => c == 0 ? v.X : c == 1 ? v.Y : v.Z;
        static Vector4 Linear(Span<Vector3> l, int c) => new Vector4(0.325735f * Channel(l[3], c), 0.325735f * Channel(l[1], c), 0.325735f * Channel(l[2], c), 0.282095f * Channel(l[0], c) - 0.078848f * Channel(l[6], c));
        static Vector4 Quadratic(Span<Vector3> l, int c) => new Vector4(0.273137f * Channel(l[4], c), 0.273137f * Channel(l[5], c), 0.236544f * Channel(l[6], c), 0.273137f * Channel(l[7], c));

        Vector3 Radiance(float sin, float angle, float bearing)
        {
            float az = MathF.Abs(MathF.IEEERemainder(angle - bearing, 2 * MathF.PI)), el = MathF.Asin(sin);
            float x = MathF.Sqrt(az / MathF.PI) * (Atmosphere.Width - 1), y = MathF.Sqrt(el / (MathF.PI / 2)) * (Atmosphere.Height - 1);
            var p = SkyPixels[Math.Clamp((int)(y + 0.5f), 0, Atmosphere.Height - 1) * Atmosphere.Width + Math.Clamp((int)(x + 0.5f), 0, Atmosphere.Width - 1)];
            return new Vector3(p.X, p.Y, p.Z);
        }

        /// <summary>Light falling on level ground, over pi: what a white card lying on the beach would send back.</summary>
        public Vector3 Daylight
        {
            get
            {
                var d = sh.Data;
                var up = new Vector3(d[0].Y + d[0].W - d[6].X, d[1].Y + d[1].W - d[6].Y, d[2].Y + d[2].W - d[6].Z);
                return Vector3.Max(up, Vector3.Zero) + LightColor * MathF.Max(0, LightDirection.Y);
            }
        }

        // ------------------------------------------------------------------ the sea

        /// <summary>Where the drawn surface is, straight over or under the eye.</summary>
        public float SeaAtEye { get; private set; }

        void Sea(WorldState world, double now, Vector3 eyePosition, float storm)
        {
            float amp = OceanWaves.HeightScale(storm), steep = OceanWaves.Steepness(storm);
            for (int i = 0; i < OceanWaves.Count; i++)
            {
                ref readonly var w = ref OceanWaves.Waves[i];
                float h = steep / (w.K * OceanWaves.Count);
                waveDir.Data[i] = new Vector4(w.DirX * w.K, w.DirZ * w.K, OceanWaves.PhaseAt(i, now), w.Amplitude * amp);
                waveShape.Data[i] = new Vector4(w.DirX * h, w.DirZ * h, w.K, h);
            }
            // Clear tropical water by day; churned up and greener in a storm.
            var c = Vector3.Lerp(new Vector3(0.62f, 0.105f, 0.060f), new Vector3(0.70f, 0.20f, 0.19f), storm);
            var k = Vector3.Lerp(new Vector3(0.52f, 0.150f, 0.115f), new Vector3(0.60f, 0.22f, 0.21f), storm);
            var reflect = Vector3.Lerp(new Vector3(0.0032f, 0.034f, 0.056f), new Vector3(0.012f, 0.034f, 0.040f), storm);
            var source = reflect * (c + k) * Daylight;
            float wave = OceanWaves.Height(eyePosition.X, eyePosition.Z, now, storm); int humps = 0;
            foreach (var kv in world.Monsters)
            {
                var at = kv.Value.Position; if (humps == Swell.Most || kv.Value.Kind == MonsterKind.Ripjaw || Vector3.DistanceSquared(at, eyePosition) > 150 * 150 || !Swell.Of(kv.Value, OceanWaves.Height(at.X, at.Z, now, storm), out var s)) continue;
                swell.Data[humps++] = new Vector4(s.X, s.Z, s.Height, 1 / (2 * s.Width * s.Width)); wave += s.At(eyePosition.X, eyePosition.Z);
            }
            swellCount.Data[0] = new Vector4(humps, 0, 0, 0); for (int i = humps; i < Swell.Most; i++) swell.Data[i] = Vector4.Zero;
            float below = wave - eyePosition.Y; SeaAtEye = wave;
            float variance = 0.003f + 0.00512f * MathF.Max(1, world.WindSpeed);
            absorb.Data[0] = new Vector4(c, variance); fade.Data[0] = new Vector4(k, 0); glow.Data[0] = new Vector4(source, Vector3.Dot(Daylight, new Vector3(0.21f, 0.72f, 0.07f)));
            eye.Data[0] = new Vector4(wave, MathF.Max(0, below), below > 0 ? 1 : 0, 0);
            // Ripples die down in a light breeze; crests start to break when the storm steepens them.
            ripple.Data[0] = new Vector4(Math.Clamp(0.35f + world.WindSpeed * 0.055f, 0.3f, 1.0f), Lerp(0.42f, 0.18f, storm), Lerp(0.0f, 1.0f, Smooth(0.15f, 0.8f, storm)), desktop ? 1 : 0);
        }

        /// <summary>The clouds that matter most from here. Position and radius in one array; drift of the churning edge and density in the other.</summary>
        void Spilled(BloodCloud[] clouds, int count, Vector3 eyePosition)
        {
            int limit = desktop ? MaxClouds : 8, n = 0;
            for (int i = 0; i < count; i++)
            {
                ref var c = ref clouds[i];
                if (c.Density <= 0.004f || c.Radius <= 0.02f) continue;
                int at = n;
                if (n < limit) n++;
                else
                {
                    // Full: push out the one furthest away if this one is nearer.
                    float worst = -1;
                    for (int j = 0; j < limit; j++) { float d = Reach(blood.Data[j], eyePosition); if (d > worst) { worst = d; at = j; } }
                    if (Vector3.Distance(c.Position, eyePosition) - 2 * c.Radius >= worst) continue;
                }
                blood.Data[at] = new Vector4(c.Position, c.Radius);
                bloodInk.Data[at] = new Vector4(i * 3.7f % 11, i * 5.3f % 13, i * 7.1f % 17, c.Density);
            }
            bloodCount.Data[0] = new Vector4(n, 0, 0, 0);
            for (int j = n; j < MaxClouds; j++) { blood.Data[j] = new Vector4(0, -1000, 0, 0.01f); bloodInk.Data[j] = Vector4.Zero; }
        }

        static float Reach(Vector4 c, Vector3 eye) => Vector3.Distance(new Vector3(c.X, c.Y, c.Z), eye) - 2 * c.W;

        // ------------------------------------------------------------------ things that shine

        static readonly Vector3 fire = new Vector3(1.0f, 0.46f, 0.15f), gland = new Vector3(0.18f, 1.0f, 0.82f);
        /// <summary>One colour for every lantern: its light, its halo and, in ChumProp.hlsl, its glass.</summary>
        static readonly Vector3 flame = new Vector3(1.0f, 0.52f, 0.18f);

        /// <summary>The flame inside the lamp that hangs from the arm of a lantern post, seen from the post's foot.</summary>
        public static readonly Vector3 PostLamp = new Vector3(-0.36f, 1.265f, 0.03f);

        /// <summary>A spot on a structure. It goes along when the deck under it tilts.</summary>
        static Vector3 On(WorldState world, StructureState s, float x, float y, float z) => world.WorldPosition(s) + Vector3.Transform(new Vector3(x, y, z), world.WorldRotation(s));

        void AddWorldLights(WorldState world, double now)
        {
            float burning = CampTorches.Lit(world.Hour);
            for (int i = 0; burning > 0 && i < CampTorches.Flames.Length; i++) Lights.Add(CampTorches.Flames[i] + new Vector3(0, 0.16f, 0), fire * (3.4f * burning * SceneLights.Flicker(now, 700 + 13 * i)), 13);
            foreach (var pair in world.Structures)
            {
                var s = pair.Value;
                if (!s.Active) continue;
                switch (s.Kind)
                {
                    case StructureKind.Campfire: Lights.Add(On(world, s, 0, 0.45f, 0), fire * (3.2f * SceneLights.Flicker(now, s.Id)), 11); break;
                    case StructureKind.Forge: Lights.Add(On(world, s, 0, 0.7f, 0.6f), fire * (2.6f * SceneLights.Flicker(now, s.Id)), 8); break;
                    case StructureKind.LanternPost: Lights.Add(On(world, s, PostLamp.X, PostLamp.Y, PostLamp.Z), flame * (2.7f * (0.92f + 0.08f * SceneLights.Flicker(now, s.Id))), 11); break;
                    case StructureKind.Idol: Lights.Add(On(world, s, 0, 1.6f, 0), new Vector3(1, 0.32f, 0.16f) * 5, 24); break;
                }
            }
            foreach (var pair in world.Players)
            {
                var p = pair.Value;
                if (p.Life == LifeState.Dead) continue;
                Held(p.HeldL, p.Pose.HandL, p.Pose.HandLRot, now, p.Id); Held(p.HeldR, p.Pose.HandR, p.Pose.HandRRot, now, p.Id + 40);
            }
            foreach (var pair in world.Items)
            {
                var i = pair.Value;
                if (i.Stack.Id == ItemId.Torch || i.Stack.Id == ItemId.Lantern || i.Stack.Id == ItemId.GlowGland) Held(i.Stack, world.WorldPosition(i), world.WorldRotation(i), now, i.Id);
            }
        }

        void Held(ItemStack stack, Vector3 position, Quaternion rotation, double now, int seed)
        {
            switch (stack.Id)
            {
                case ItemId.Torch: if (position.Y > -0.1f) Lights.Add(position + Vector3.Transform(new Vector3(0, 0.38f, 0), rotation), fire * (1.7f * SceneLights.Flicker(now, seed)), 8); break;
                case ItemId.Lantern: Lights.Add(position + Vector3.Transform(new Vector3(0, -0.16f, 0), rotation), flame * (2.0f * (0.92f + 0.08f * SceneLights.Flicker(now, seed))), 9); break;
                case ItemId.GlowGland: Lights.Add(position, gland * 0.5f, 3.5f); break;
            }
        }
    }
}
