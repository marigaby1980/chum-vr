// What every CHUM shader shares: the look values WorldLook.cs computes each frame, light, and everything the eye looks
// through (haze, sea water, blood). No shader needs the depth or opaque texture; Ocean uses them on desktop only.
#ifndef CHUM_CORE_INCLUDED
#define CHUM_CORE_INCLUDED

// Desktop asks for more with a global keyword. Whatever forgets to set it gets the cheap path, which is what Quest needs.
#if !defined(CHUM_DESKTOP)
    #define CHUM_QUEST 1
#endif

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

float4 _ChumTime;            // seconds, hour, storm, night
float4 _ChumSky;             // bearing of the light (x, z), its elevation, 1 = moon
float4 _ChumSun;             // direction
float4 _ChumDisc;            // radiance of the disc, 1 = moon
float4 _ChumSH[7];           // light from all round, Unity's spherical harmonics layout
float4 _ChumHaze;            // density per metre, 1 / scale height, sine of the elevation whose colour it takes, most it may hide
float4 _ChumWaterAbsorb;     // light lost per metre looked through, mean square slope of the wind ripples
float4 _ChumWaterFade;       // daylight lost per metre of depth
float4 _ChumWaterGlow;       // light scattered back per metre at the surface, brightness of the day
float4 _ChumEye;             // height of the surface over the eye, depth of the eye, 1 = under water
float4 _ChumMap;             // 1 / width of the map, texel, half width, how much skylight goes where the low light is blocked
float4 _ChumWind;            // direction (x, z), speed, strength
float4 _ChumRipple;          // ripple strength, pinch at which crests break, how white they are, desktop
float4 _ChumFlash;           // lightning: direction, brightness
float4 _ChumNight;           // moon direction, how clearly stars show
float4 _ChumCloudLight, _ChumCloudShape;
float4 _ChumLightPos[8], _ChumLightColor[8], _ChumLightCount;
float4 _ChumBlood[16], _ChumBloodInk[16], _ChumBloodCount;

TEXTURE2D(_ChumSkyTex); TEXTURE2D(_ChumClouds); TEXTURE2D(_ChumHeightMap); TEXTURE2D(_ChumNoise); TEXTURE2D(_ChumCaustics);
SAMPLER(sampler_TrilinearRepeat_Aniso8);

#define CHUM_TIME _ChumTime.x

// ---------------------------------------------------------------- small things
half ChumLum(half3 c) { return dot(c, half3(0.21, 0.72, 0.07)); }
float ChumHash(float2 p) { float3 q = frac(p.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
half ChumSq(half x) { return x * x; }

/// Ground height and distance to the waterline at a place on the map.
float2 ChumGround(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_ChumHeightMap, sampler_LinearClamp, xz * _ChumMap.x + 0.5, 0).rg; }

// ---------------------------------------------------------------- sky
/// Colour of the clear sky. Directions below the horizon read the horizon.
half3 ChumSkyColor(float3 d)
{
    float flat = max(length(d.xz), 1e-4);
    float around = acos(clamp(dot(d.xz, _ChumSky.xy) / flat, -1, 1));
    float up = atan2(max(d.y, 0), flat);
    float2 uv = sqrt(float2(around * INV_PI, up * (2 * INV_PI)));
    return SAMPLE_TEXTURE2D_LOD(_ChumSkyTex, sampler_LinearClamp, uv * (float2(63, 47) / float2(64, 48)) + 0.5 / float2(64, 48), 0).rgb;
}

/// Lightning inside the clouds: the patch the strike comes out of glows from within, the rest of the ceiling answers faintly.
half3 ChumFlashGlow(float3 d)
{
    UNITY_BRANCH
    if (_ChumFlash.w < 0.004) return 0;
    float2 b = normalize(_ChumFlash.xz + 1e-4);
    half close = pow(saturate(dot(d, normalize(float3(b.x, 0.50, b.y)))), 12);
    float2 q = d.xz / (max(d.y, 0) + 0.22);
    half n = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q * 0.085 + _ChumFlash.xz, 0).r * 0.66 + SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q * 0.31, 0).g * 0.34;
    return half3(0.60, 0.74, 1.15) * (_ChumFlash.w * (0.05 + 1.25 * close) * (0.20 + 1.25 * smoothstep(0.30, 0.74, n)));
}

/// Cloud layer: colour already multiplied by how much of it there is, and what still shines through. blur is a mip level.
half4 ChumCloudLayer(float3 d, float blur)
{
    float2 uv = float2(atan2(d.x, d.z) * (0.5 * INV_PI) + 0.5, sqrt(saturate(atan2(d.y, max(length(d.xz), 1e-4)) * (2 * INV_PI))));
    half4 c = SAMPLE_TEXTURE2D_LOD(_ChumClouds, sampler_LinearRepeat, float2(uv.x, clamp(uv.y, 0.02, 0.985)), blur);
    return lerp(half4(0, 0, 0, 1), c, saturate(d.y * 60));
}

/// Cold light of a strike on a surface: from the lit ceiling, hard from the side of the bolt, and along the edges of
/// whatever stands between it and the eye, which is what makes a crew stand out against the night.
half3 ChumFlashOn(half3 n, half3 V)
{
    UNITY_BRANCH
    if (_ChumFlash.w < 0.004) return 0;
    half3 from = _ChumFlash.xyz;
    half side = saturate(dot(n, from) * 0.8 + 0.2), rim = pow(1 - saturate(dot(n, V)), 3) * saturate(0.35 - 0.65 * dot(V, from));
    return half3(0.66, 0.84, 1.28) * (_ChumFlash.w * (0.22 + 0.30 * saturate(n.y) + 1.9 * side * side + 4.5 * rim));
}

/// Raindrops landing on something level: rings that widen and die. xy slope, z white.
half3 ChumRainRings(float2 xz)
{
    half3 sum = 0;
    for (int k = 0; k < 2; k++)
    {
        float2 p = xz * (k == 0 ? 6.3 : 9.4) + k * 17.3, cell = floor(p);
        float h = ChumHash(cell + k * 31), beat = CHUM_TIME * (1.6 + 0.7 * h) + h * 9, turn = floor(beat), t = beat - turn;
        float2 v = p - cell - 0.3 - 0.4 * float2(ChumHash(cell + turn * 1.7), ChumHash(cell - turn * 2.3));
        float r = length(v), wave = exp(-pow((r - t * 0.30) * 18, 2)) * ChumSq(1 - t);
        wave *= saturate(0.35 + 1.1 * dot(v / max(r, 0.01), float2(cos(h * 40), sin(h * 40))));     // a drop falls aslant: part of a ring, never a hoop
        sum += half3(v / max(r, 0.01) * wave, wave * 0.35 + exp(-r * r * 700) * saturate(1 - t * 5));
    }
    return sum;
}

half3 ChumAmbient(half3 n)
{
    half4 a = half4(n, 1);
    half3 l = half3(dot(_ChumSH[0], a), dot(_ChumSH[1], a), dot(_ChumSH[2], a));
    half4 b = n.xyzz * n.yzzx;
    l += half3(dot(_ChumSH[3], b), dot(_ChumSH[4], b), dot(_ChumSH[5], b)) + _ChumSH[6].rgb * (n.x * n.x - n.y * n.y);
    return max(l, 0);
}

// ---------------------------------------------------------------- what the eye looks through
/// Light under water comes from above, so the sea itself glows towards the surface, most of all round the bent sun, and
/// darkens below: that is how a swimmer knows which way is up. One factor for everything seen in a direction, so that open
/// water, the far bed and the surface all fade into the same colour.
half ChumUpGlow(float3 d, float s)
{
    float2 h = _MainLightPosition.xz * 0.752;
    float3 bent = float3(h.x, sqrt(1 - dot(h, h)), h.y);
    float up = d.y * 0.5 + 0.5;
    half k = 0.40 + 0.34 * up + 2.6 * up * up * up + 1.1 * pow(saturate(dot(d, bent)), 5);
#if defined(CHUM_DESKTOP)
    // Beams that spread from the sun far out into the blue.
    float3 x = normalize(cross(bent, float3(0.31, 0, 0.95))), y = cross(x, bent);
    float2 p = float2(dot(d, x), dot(d, y));
    half n = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, p / max(length(p), 0.05) * 0.40 + CHUM_TIME * 0.005, 0).r;
    k *= 1 + (n - 0.45) * 1.0 * saturate(0.8 + d.y * 1.6) * (1 - exp(-s * 0.09));
#endif
    // The glow belongs to the far water. What is close stays clear and keeps its colours.
    return lerp(0.55, k, 1 - exp(-s * 0.20));
}

/// Blood that has mixed with the water, between two points: how much light gets through it, and how much red it adds. It is only a gloom
/// round a kill: in the water the strands of Chum/Ink show the blood itself, and from above the sea does (ChumSlick in ChumOcean.hlsl).
void ChumBloodFog(float3 from, float3 d, float s, float start, float air, inout half3 through, inout half3 add)
{
    int n = (int)_ChumBloodCount.x;
    float tau = 0; float3 lit = 0;
    UNITY_LOOP
    for (int i = 0; i < n; i++)
    {
        float r = _ChumBlood[i].w;
        float3 c = _ChumBlood[i].xyz - from;
        float t = clamp(dot(c, d), 0, s);
        float3 q = d * t - c;
        float x = dot(q, q) / (r * r);
        if (x > 1.7) continue;
        // Billows: the edge is pushed in and out by noise that turns over slowly.
        float3 p = q / r;
        float2 uv = (abs(d.y) > 0.6 ? p.xz : float2(p.x + p.z, p.y * 1.4)) * 0.23 + _ChumBloodInk[i].xy * 0.37;
        half2 w = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, uv + CHUM_TIME * 0.006, 0).rb;
        x *= 0.85 + 1.2 * w.x * w.x + 0.35 * (1 - w.y);
        // Falls off from the middle on, so that the cloud has no edge to see.
        float soft = ChumSq(saturate(1 - x));
        float reach = r * sqrt(max(0, 1 - min(x, 1)));
        float chord = max(0, min(s, t + reach) - max(0, t - reach));
        float here = _ChumBloodInk[i].w * soft * chord * (0.75 + 0.5 * w.y) / sqrt(0.35 + r);
        // Every cloud is lit at its own depth; one light for the whole ray would break along the horizon.
        tau += here; lit += here * exp(-_ChumWaterFade.rgb * max(0, start - d.y * t));
    }
    if (tau <= 0) return;
    float3 light = _ChumWaterGlow.w * lit / tau;
    // Under water it mostly darkens: every bit of red light added over blue would show as violet.
    // From a raft or the beach it colours what swims in it a little more. For an eye right over the water it is what it is for one in it, or every
    // wave that washes over a swimmer would switch from one to the other. Nor on what is just under the surface: your own hands would turn into red lamps.
    float slick = smoothstep(0.4, 2.0, air), deep = saturate(s / 1.3);
    light.r = lerp(light.r, light.g, 0.5) * lerp(0.30, 1, slick);
    tau = lerp(0.42 * (1 - exp(-tau * 0.8)), 0.80 * (1 - exp(-tau * 0.8)) * deep * deep * (3 - 2 * deep), slick);
    // It swallows blue before anything else: red over blue that is still there would be violet.
    half3 passing = exp(-tau * half3(0.35, 1.05, 1.70));
    half3 red = half3(0.26, 0.012, 0.007) * light * (1 - passing.b);
    add = add * passing + red * (0.35 + 0.65 * exp(-tau * 0.5));
    through *= passing;
}

/// Red light is the first thing water takes away, and with it all that makes flesh look like flesh. Eyes and cameras make up for that,
/// so raw things get part of it back: what to add to their colour for this much depth.
half3 ChumRaw(half3 albedo, half3 n, float depth)
{
    if (depth <= 0) return 0;
    half3 gone = 1 - exp(-_ChumWaterFade.rgb * depth);
    half light = ChumLum(ChumAmbient(half3(0, 1, 0))) * 0.75 + ChumLum(_MainLightColor.rgb) * (0.16 + 0.20 * saturate(n.y));
    return albedo * half3(1, 0.55, 0.5) * gone * light * exp(-0.05 * depth);
}

/// Everything between the eye and P as "colour * through + add". water = height of the surface above or below P.
void ChumMedium(float3 P, float water, out half3 through, out half3 add)
{
    float3 v = P - _WorldSpaceCameraPos;
    float dist = max(length(v), 1e-3);
    float3 d = v / dist;
    float below = water - P.y, eyeBelow = _ChumEye.x - _WorldSpaceCameraPos.y;
    through = 1; add = 0;
    UNITY_BRANCH
    if (below > 0 || eyeBelow > 0)
    {
        float s, run, start = 0, up = d.y;
        float3 from = _WorldSpaceCameraPos;
        if (eyeBelow > 0) { s = run = below >= 0 ? dist : dist * eyeBelow / (eyeBelow - below); start = eyeBelow; }
        else
        {
            // Light bends down when it goes in, so even a glancing look reaches the bottom of a shallow lagoon quickly.
            up = -sqrt(1 - 0.5655 * dot(d.xz, d.xz)); s = below / -up;
            // The air ends at the surface. Counted on down to the sea bed, its haze would lay a pale ghost of the bottom under the waves.
            run = dist; dist *= -eyeBelow / (below - eyeBelow); run -= dist;
            // Bodies are drawn where the straight line of sight meets them. Blood and lamps have to lie on that line too, or they float beside them.
            from += d * dist;
        }
        float3 c = _ChumWaterAbsorb.rgb, k = _ChumWaterFade.rgb, e = c - k * up;
        e = abs(e) < 1e-3 ? 1e-3 : e;
        // For an eye in the water red lives on for a few metres longer than it should: blood has to stay red.
        through = exp(-c * (eyeBelow > 0 ? float3(s * s / (s + 2.5), s, s) : float3(s, s, s)));
        add = _ChumWaterGlow.rgb * exp(-k * start) * (1 - exp(-e * s)) / e * (eyeBelow > 0 ? ChumUpGlow(d, s) : 1);
        #if defined(CHUM_DESKTOP)
        // Lures and lanterns light up the water round them.
        int n = (int)_ChumLightCount.x;
        for (int i = 0; i < n; i++)
        {
            float3 q = _ChumLightPos[i].xyz - from;
            float t = dot(q, d), h = sqrt(max(dot(q, q) - t * t, 0) + 0.02);
            float glow = (atan((run - t) / h) + atan(t / h)) / h;
            add += _ChumLightColor[i].rgb * exp(-c * max(t, 0) * 0.8) * (0.016 * max(glow, 0) * saturate(1.6 - h * sqrt(_ChumLightPos[i].w)) * step(_ChumLightPos[i].y, water + 0.1));
        }
        #endif
        if (_ChumBloodCount.x > 0) ChumBloodFog(from, d, run, start, eyeBelow > 0 ? 0 : dist, through, add);
        if (eyeBelow > 0) return;
    }
    float x = d.y * dist * _ChumHaze.y;
    float depth = _ChumHaze.x * dist * exp(-max(_WorldSpaceCameraPos.y, 0) * _ChumHaze.y) * (abs(x) < 1e-3 ? 1 : (1 - exp(-x)) / x);
    float hide = min(1 - exp(-depth), _ChumHaze.w);
    half3 air = ChumSkyColor(float3(d.x, max(d.y, _ChumHaze.z), d.z));
    through *= 1 - hide;
    add = add * (1 - hide) + air * hide;
}

/// The look of water nobody can see the bottom of, along a ray that starts at this depth.
half3 ChumDeep(float up, float start)
{
    float3 e = max(_ChumWaterAbsorb.rgb - _ChumWaterFade.rgb * up, 0.02);
    float3 seen = _ChumWaterGlow.rgb * exp(-_ChumWaterFade.rgb * start) / e;
    return up > 0 ? seen * (1 - exp(-e * start / max(up, 0.05))) : seen;
}

// ---------------------------------------------------------------- light
/// Bright net of refracted light on whatever lies under the surface. Averages one.
half3 ChumCaustics(float3 P, float depth)
{
    float3 l = _MainLightPosition.xyz;
    float2 lean = l.xz * 0.752;
    float2 uv = P.xz + lean / sqrt(1 - dot(lean, lean)) * depth;
    float t = CHUM_TIME;
    half3 a = SAMPLE_TEXTURE2D(_ChumCaustics, sampler_TrilinearRepeat, uv * 0.21 + t * float2(0.021, 0.013)).rgb;
    half3 b = SAMPLE_TEXTURE2D(_ChumCaustics, sampler_TrilinearRepeat, float2(uv.y, -uv.x) * 0.27 + t * float2(-0.017, 0.024)).rgb;
    half3 c = min(a, b);
    half k = saturate(depth * 2.5) * exp(-depth * 0.09);
    return lerp(1, c * c * 14.0, k);
}

half ChumShadow(float3 P)
{
#if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    half s = MainLightRealtimeShadow(TransformWorldToShadowCoord(P));
    return lerp(s, 1, GetMainLightShadowFade(P));
#else
    return 1;
#endif
}

struct ChumSurface
{
    half3 albedo, normal, emission;
    half metallic, smoothness, occlusion;
    half translucency;       // light that comes through from behind: leaves, thin skin, fins, sails
};

half ChumGgx(half3 n, half3 v, float3 l, half rough)
{
    float3 h = SafeNormalize(l + float3(v));
    float nh = saturate(dot(float3(n), h)), lh = saturate(dot(l, h)), a = rough * rough, d = nh * nh * (a - 1) + 1.00001;
    return min(a / (d * d * max(0.1, lh * lh) * (rough * 4 + 2)), 60);
}

half3 ChumLight(ChumSurface s, float3 P, half3 V, float water)
{
    half3 f0 = lerp(0.04, s.albedo, s.metallic), diffuse = s.albedo * (1 - s.metallic);
    half pr = 1 - s.smoothness, rough = max(pr * pr, 0.012);
    half nv = saturate(dot(s.normal, V));
    float depth = water - P.y;
    float3 L = _MainLightPosition.xyz;
    half open = ChumShadow(P);
    // Most of the light of an evening sky comes from round the sun. What blocks the sun from level ground blocks much of that too.
    half3 sun = _MainLightColor.rgb * open, sky = ChumAmbient(s.normal) * (1 - _ChumMap.w * (1 - open) * saturate(s.normal.y * 2 - 0.9));
    half3 R = reflect(-V, s.normal);
    half3 mirror = lerp(ChumSkyColor(float3(R.x, abs(R.y), R.z)), ChumAmbient(R), saturate(pr * 1.35)) * lerp(saturate(0.55 + R.y * 2.2), 1, pr);
    UNITY_BRANCH
    if (depth > 0)
    {
        half3 k = exp(-_ChumWaterFade.rgb * depth);
        // Wet skin hardly mirrors in water, which bends light nearly as much as it does itself.
        f0 *= 0.3;
        sun *= k * ChumCaustics(P, depth);
        // Down here light comes from the bright ceiling above and a little from the water all round.
        sky = lerp(sky, ChumAmbient(half3(0, 1, 0)), 0.5) * k * (0.84 + 0.30 * s.normal.y);
        mirror = sky * 0.6;
    }
    half nl = dot(s.normal, L);
    half3 lit = sun * saturate(nl);
    half3 c = diffuse * lit + f0 * ChumGgx(s.normal, V, L, rough) * lit;
    // Leaves and fins: what the far side catches shines through, strongest when looking towards the light.
    half back = saturate(-nl * 0.85 + 0.15) + pow(saturate(dot(-V, half3(L))), 6) * 0.7;
    c += s.albedo * sun * (s.translucency * back);

    half3 around = sky + ChumFlashOn(s.normal, V) * (depth > 0 ? exp(-0.12 * depth) : 1);
    half gloss = s.occlusion * s.occlusion;
    half3 fr = f0 + (max(1 - pr, f0) - f0) * pow(1 - nv, 5);
    c += diffuse * around * s.occlusion + s.albedo * around * (s.translucency * 0.35 * s.occlusion) + mirror * fr * lerp(gloss, 1, saturate(gloss + nv - 0.4)) * (1 - 0.35 * pr);

    int n = (int)_ChumLightCount.x;
    UNITY_LOOP
    for (int i = 0; i < n; i++)
    {
        float3 q = _ChumLightPos[i].xyz - P;
        float d2 = dot(q, q), edge = saturate(1 - ChumSq(d2 * _ChumLightPos[i].w));
        if (edge <= 0) continue;
        float3 l = q / sqrt(d2);
        half3 e = _ChumLightColor[i].rgb * (edge * edge / (d2 + 0.12));
        half w = dot(s.normal, l);
        c += e * (diffuse * saturate(w * 0.92 + 0.08) + s.albedo * s.translucency * saturate(-w) + f0 * ChumGgx(s.normal, V, l, max(rough, 0.03)) * saturate(w));
    }
    return c + s.emission;
}

/// Quest draws straight to the screen, so each shader ends with the film curve that URP applies for desktop.
half3 ChumFinish(half3 c)
{
#if defined(CHUM_QUEST)
    c = max(c, 0) * 0.92;
    // Film loses its colour in the highlights. Without that a low sun, which has no blue left, burns the horizon lemon yellow.
    c += max(ChumLum(c) - 0.8, 0) * 0.20;
    c = (c * (2.35 * c + 0.03)) / (c * (2.30 * c + 0.72) + 0.14);
#endif
    return c;
}

// ---------------------------------------------------------------- wind
/// Everything that grows or hangs moves with this. amount: 0 rigid, 1 leaf tip.
float3 ChumSway(float3 P, float3 root, float amount, float water)
{
    float t = CHUM_TIME, phase = dot(root.xz, float2(0.37, 0.61));
    float2 w = _ChumWind.xy;
    if (P.y < water)
    {
        // Under water everything leans to and fro with the swell.
        float s = sin(t * 0.9 + phase + P.y * 0.7) * 0.32 * amount;
        return P + float3(s, -abs(s) * 0.15, cos(t * 0.63 + phase * 1.7 + P.y * 0.5) * 0.24 * amount);
    }
    float gust = 0.55 + 0.45 * sin(t * 0.7 - dot(P.xz, w) * 0.11 + phase * 0.2);
    float lean = amount * _ChumWind.w * gust;
    float flutter = sin(t * 5.1 + dot(P, float3(3.1, 2.3, 2.7))) * 0.045 + sin(t * 2.3 + phase * 3 + P.y) * 0.07;
    float side = lean * 0.42 + flutter * amount * (0.35 + _ChumWind.w);
    return P + float3(w.x * side - w.y * flutter * amount * 0.5, -side * side * 0.35 + flutter * amount * 0.6, w.y * side + w.x * flutter * amount * 0.5);
}

// ---------------------------------------------------------------- shared vertex plumbing
float3 _LightDirection;

float4 ChumShadowClip(float3 positionWS, float3 normalWS)
{
    return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection)));
}

half3x3 ChumFrame(half3 n, half4 t)
{
    half3 b = cross(n, t.xyz) * (t.w * GetOddNegativeScale());
    return half3x3(t.xyz, b, n);
}
#endif
