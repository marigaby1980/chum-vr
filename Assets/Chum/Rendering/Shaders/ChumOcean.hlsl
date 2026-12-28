// The sea from both sides. Everything under water already carries its own murk (see ChumMedium), so this surface only
// bends, mirrors, glitters and foams. Desktop bends what is behind it with the opaque texture; Quest just blends over it.
#ifndef CHUM_OCEAN_INCLUDED
#define CHUM_OCEAN_INCLUDED
#include "ChumWaves.hlsl"
#if defined(CHUM_DESKTOP)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#endif

TEXTURE2D(_ChumRipples); TEXTURE2D(_ChumFoam);

CBUFFER_START(UnityPerMaterial)
    float4 _Foam;       // crest, shore, unused, unused
CBUFFER_END

struct Attributes
{
    float4 positionOS : POSITION;
    float4 uv : TEXCOORD0;          // x spacing of the grid here
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float4 positionWS : TEXCOORD0;  // w = damping near the shore
    float2 rest : TEXCOORD1;
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings OceanVert(Attributes i)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 P = TransformObjectToWorld(i.positionOS.xyz);
    o.rest = P.xz;
    float shore = ChumShoreFactor(-ChumGround(P.xz).x);
    P = float3(P.x, 0, P.z) + ChumWaveOffset(P.xz, shore, i.uv.x); P.y += ChumSwell(P.xz);
    o.positionWS = float4(P, shore);
    o.positionCS = TransformWorldToHClip(P);
    return o;
}

struct Ripple { float2 slope; float lost; };

/// Wind ripples in three sizes. What a mip level has averaged away comes back as roughness, so glitter widens with distance.
Ripple ChumRipples(float2 xz, float strength, float footprint)
{
    float2 w = _ChumWind.xy, side = float2(w.y, -w.x), p = float2(dot(xz, side), dot(xz, w));
    float t = CHUM_TIME;
    Ripple r; r.slope = 0; r.lost = 0;
    half patches = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, xz * 0.0085 - w * t * 0.004).r;
    strength *= 0.55 + 0.9 * patches;
#if defined(CHUM_DESKTOP)
    const int layers = 3;
#else
    const int layers = 2;
#endif
    const float3 kind[3] = { float3(1 / 6.0, 0.34, 0.62), float3(1 / 19.0, 0.66, 0.60), float3(1 / 2.3, 0.23, 0.42) }; // scale, speed, weight
    for (int i = 0; i < layers; i++)
    {
        // The smallest are gone by the time they would be no more than a pixel of glitter.
        float near = i == 2 ? saturate(1.5 - footprint * 22) : 1;
        float2 lean = i == 0 ? float2(0.94, 0.34) : i == 1 ? float2(0.97, -0.24) : float2(0.88, -0.47);
        float2 q = float2(p.x * lean.x - p.y * lean.y, p.x * lean.y + p.y * lean.x) * kind[i].x;
        // A little blurred on purpose: ripples as small as a pixel break the mirror into dashes that crawl in a headset.
        half4 s = SAMPLE_TEXTURE2D_BIAS(_ChumRipples, sampler_TrilinearRepeat_Aniso8, q - float2(0.03 * i, kind[i].y * kind[i].x) * t, 0.9);
        float2 g = (s.rg * 2 - 1) * (0.8 * kind[i].z * near);
        g = float2(g.x * lean.x + g.y * lean.y, -g.x * lean.y + g.y * lean.x);
        r.slope += side * g.x + w * g.y;
        r.lost += max(ChumSq(s.b * kind[i].z) - dot(g, g), 0);
    }
    r.slope *= strength; r.lost *= strength * strength;
    return r;
}

/// Sky, clouds and light disc in a direction, softened by a mip level.
half3 ChumHeaven(float3 d, float blur)
{
    half4 cloud = ChumCloudLayer(d, blur);
    return ChumSkyColor(d) * cloud.a + cloud.rgb;
}

half ChumFoamCover(float2 xz, float amount, half2 warp)
{
    float t = CHUM_TIME;
    half3 a = SAMPLE_TEXTURE2D(_ChumFoam, sampler_TrilinearRepeat_Aniso8, xz * 0.24 + warp + t * float2(0.008, 0.005)).rgb;
    half3 b = SAMPLE_TEXTURE2D(_ChumFoam, sampler_TrilinearRepeat_Aniso8, float2(xz.y, -xz.x) * 0.61 + warp * 1.7 - t * float2(0.011, 0.004)).rgb;
    half lace = a.r * 0.72 + b.r * 0.38, froth = a.b * 0.5 + b.g * 0.6;
    // Thin foam is a net; thick foam closes the holes and fills with bubbles.
    half net = saturate((lace - (1 - amount) * 0.92) * 3.2);
    return saturate(max(net * 0.9, saturate((froth + amount * 1.55 - 1.35) * 2.2)));
}

/// Blood in the water for somebody who looks down on it: a cloud with a torn, curling edge, nearly black where it is thick and rosy where it thins out.
/// rgb: its light, premultiplied, a: how much of the water's own picture it hides. It is part of the surface because Quest works the medium out at the corners of the mesh.
half4 ChumSlick(float3 P, float3 I, float dist)
{
    // Each cloud is met where the line of sight reaches the upper half of it, so that it lies round the body it came from.
    float2 down = I.xz / max(-I.y, 0.25), p = P.xz + down * 0.4;
    float t = CHUM_TIME;
    half4 wide = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, p * 0.075 + t * float2(0.0040, -0.0030));
    half4 fine = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, p * 0.27 + (wide.rg - 0.5) * 0.45 + t * float2(-0.0060, 0.0045));
    half torn = wide.g * 0.55 + fine.r * 0.65 - 0.62;
    float thick = 0, under = 0;
    int n = (int)_ChumBloodCount.x;
    UNITY_LOOP
    for (int i = 0; i < n; i++)
    {
        float r = _ChumBlood[i].w, deep = P.y - _ChumBlood[i].y;
        float2 q = P.xz + down * max(deep - 0.5 * r, 0.1) - _ChumBlood[i].xz;
        float x = dot(q, q) / (r * r);
        if (x > 2.4) continue;
        half here = saturate(1 - 0.85 * x - torn * (0.35 + 1.25 * x));
        here *= here * (1.5 - 0.5 * here) * _ChumBloodInk[i].w * exp(-0.30 * max(deep - r, 0));
        thick += here; under += here * max(deep - 0.6 * r, 0);
    }
    if (thick < 0.003) return 0;
    under /= thick; thick *= 0.70 + 0.45 * fine.b + 0.30 * wide.r;
    half3 light = _ChumWaterGlow.w * exp(-(_ChumWaterFade.rgb + _ChumWaterAbsorb.rgb * 0.8) * under); light.r = lerp(light.r, light.g, 0.4);
    half3 red = lerp(half3(0.135, 0.0070, 0.0065), half3(0.048, 0.0020, 0.0024), saturate(thick * 0.9));
    // It swallows the blue behind it before it gives back any red, or its edge would be violet. Never quite closed: teeth and limbs show in it.
    // For an eye right over the water it is what it is for one in it (see ChumBloodFog).
    return half4(red * light * (1 - exp(-1.9 * thick)), 0.93 * (1 - exp(-3.1 * thick))) * smoothstep(0.4, 2.0, dist);
}

half4 OceanFrag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 P = i.positionWS.xyz, v = P - _WorldSpaceCameraPos;
    float dist = length(v);
    float3 I = v / dist, V = -I;
    float shore = i.positionWS.w;
    float2 ground = ChumGround(P.xz);
    float depth = max(P.y - ground.x, 0);

    float pinch, lost;
    float footprint = max(length(ddx(i.rest)), length(ddy(i.rest)));
    float3 big = ChumWaveNormal(i.rest, shore, footprint, pinch, lost);
    UNITY_BRANCH
    if (_ChumSwellCount.x > 0) { float2 g = ChumSwellSlope(P.xz) * big.y; big = normalize(big - float3(g.x, 0, g.y)); }
    Ripple r = ChumRipples(i.rest, _ChumRipple.x * lerp(0.45, 1, saturate(depth * 0.35)), footprint);
    float3 N = normalize(big + float3(-r.slope.x, 0, -r.slope.y));
    float variance = lost + r.lost + 0.0012;

    float3 L = _MainLightPosition.xyz;
    half3 sun = _MainLightColor.rgb;
    // The edge of a shadow frays on ripples. Two looks half a step apart: a sail's shadow would otherwise cut the sun's road like a ruler.
    float3 fray = float3(r.slope.x, 0, r.slope.y) * 2.2 + big * float3(1.5, 0, 1.5);
    half shade = ChumShadow(P + fray);
#if defined(CHUM_DESKTOP)
    shade = 0.5 * (shade + ChumShadow(P - fray.zyx * float3(1, 0, -1)));
#endif
    half3 day = ChumAmbient(half3(0, 1, 0));

    half3 through, add;
    UNITY_BRANCH
    if (!front)
    {
        ChumMedium(P, P.y, through, add);
        // ------------------------------------------------ from below: a round window on the sky, a glowing ceiling outside it
        float3 n = -N;
        if (dot(n, V) < 0.02) n = normalize(n + V * (0.02 - dot(n, V)));
        // Real water opens the window 49 degrees from straight up. Ours is wider, because the way out has to show even to
        // somebody who looks ahead, and its rim melts instead of being cut out of paper.
        const float bend = 1.13;
        float ci = saturate(dot(n, V)), k = 1 - bend * bend * (1 - ci * ci), ct = sqrt(max(k, 0));
        half inside = smoothstep(-0.20, 0.26, k);
        float3 T = normalize(bend * I + (bend * ci - ct) * n);
        half3 window = ChumHeaven(normalize(float3(T.x, max(T.y, 0.28), T.z)), 2.2);
        float hot = saturate(dot(T, L));
        window += sun * (pow(hot, 420) * 9 + pow(hot, 40) * 0.9 + pow(hot, 6) * 0.20);
    #if defined(CHUM_DESKTOP)
        // What stands above the water shows through the window, bent: hulls, legs, the shore.
        float2 uv = GetNormalizedScreenSpaceUV(i.positionCS) + mul((float3x3)UNITY_MATRIX_V, N - float3(0, 1, 0)).xy * 0.05;
        float behind = SampleSceneDepth(uv);
        if (behind > 1e-6 && LinearEyeDepth(behind, _ZBufferParams) > i.positionCS.w) window = min(max(SampleSceneColor(uv) - add, 0) / max(through, 0.05), 6);
    #endif
        // Outside the window it mirrors the deep, and shines by itself with what came in elsewhere, more the nearer the window is.
        float3 M = reflect(I, n);
        half3 mirror = ChumDeep(min(M.y, -0.05), 0) * ChumUpGlow(M, 40);
        half leak = smoothstep(-0.62, 0.05, k), wave = saturate(0.55 + dot(r.slope, normalize(L.xz + 1e-3)) * 2.0 + big.x * 0.4);
        half3 body = (day + sun * saturate(L.y) * 0.7) * half3(0.035, 0.20, 0.235) * (0.24 + 2.3 * leak * leak) * (0.45 + 0.9 * wave);
        half3 c = lerp(mirror + body, window, inside);
        half scum = ChumFoamCover(P.xz, saturate(_Foam.x * smoothstep(_ChumRipple.y, _ChumRipple.y + 0.4, pinch) * _ChumRipple.z), 0);
        c = lerp(c, day * 0.35, scum * 0.7);
        return half4(ChumFinish(c * through + add), 0);
    }

    // ---------------------------------------------------- from above
    half storm = _ChumTime.z, rain = saturate(storm * 2.5 - 1.25) * saturate(1.3 - dist * 0.10), splash = 0;
    if (rain > 0.01) { half3 ring = ChumRainRings(P.xz); N = normalize(N + float3(ring.x, 0, ring.y) * (0.50 * rain)); splash = ring.z * rain; }
    // Faces that would turn away from the eye are eased round, never clamped: a hard limit draws a thin line round every fleck of sky.
    float turned = dot(N, V); N = normalize(N + V * (0.5 * (sqrt(turned * turned + 0.012) - turned)));
    // Ripples too small for the texture blur what the sea mirrors, near by as well as far away: one sea, not two.
    float nv = saturate(dot(N, V)), rough = sqrt(variance + 0.0050 + 0.022 * storm);
    // Rough water mirrors less at a glance than a flat sheet would (Bruneton 2010).
    // Close to the eye the swell under it is left out of this: seen from just above the water one side of every small wave would be
    // dark glass and the other milk, with an edge between them that looks like the border of two seas. The milk sets in over four metres.
    float open = smoothstep(0.5, 6.0, dist), seen01 = lerp(saturate(dot(normalize(N - big * float3(0.8, 0, 0.8) * (1 - open)), V)), nv, open);
    half fresnel = 0.02 + 0.98 * pow(1 - seen01, 5 * exp(-2.69 * rough)) / (1 + 22.7 * pow(rough, 1.5)) * (0.32 + 0.68 * open);

    // We mostly see the faces that lean towards us, and those mirror the sky higher up: that is why the sea is darker than the horizon.
    float3 R = reflect(I, N);
    R.y = sqrt(R.y * R.y + 0.004 + rough * rough * 0.5) + rough * 1.25 * saturate(1 - nv * 2);
    R = normalize(R);
    half3 mirror = ChumHeaven(R, saturate(rough * 7) * 3.5 + 1.8);
    mirror = lerp(mirror, day * 0.8, 0.50 * saturate(1.35 - dist * 0.20)) + ChumFlashGlow(R);

    // The sun's road: every ripple that happens to face half way.
    float3 H = normalize(L + V);
    float nh = saturate(dot(N, H)), alpha2 = max(variance * 1.7, 0.00045), c2 = max(nh * nh, 1e-3);
    float vis = 0.25 / max(nv * saturate(dot(N, L)) + 0.08, 0.08);
    // Slopes of a real sea are spread like a bell (Cox and Munk). A curve with long tails would lay a grey veil over all the water on the sunny side.
    half glint = min(exp((c2 - 1) / (c2 * alpha2)) * INV_PI / (alpha2 * c2 * c2) * vis, 900) * (0.02 + 0.98 * pow(1 - saturate(dot(V, H)), 5)) * saturate(dot(N, L) * 8);
    half3 road = sun * (glint * shade);
    road /= 1 + 0.10 * ChumLum(road);                           // bright, but never a flood
    // A swimmer's eye is a hand above the water, where one ripple fills the view: the sun in it would be a soft white lamp, not glitter.
    road *= smoothstep(0.15, 0.85, dist);
    if (_ChumFlash.w > 0.01)
    {
        // The bolt lays a cold road of its own.
        float3 F = normalize(float3(_ChumFlash.x, 0.30, _ChumFlash.z));
        float nf = saturate(dot(N, normalize(F + V)));
        road += half3(0.66, 0.84, 1.28) * (_ChumFlash.w * (pow(nf, 180) * 4 + pow(nf, 30) * 0.26));
    }
#if defined(CHUM_DESKTOP)
    // Lanterns and fires on the waves.
    int lamps = (int)_ChumLightCount.x;
    for (int j = 0; j < lamps; j++)
    {
        float3 q = _ChumLightPos[j].xyz - P;
        float d2 = dot(q, q), rim = saturate(1 - ChumSq(d2 * _ChumLightPos[j].w));
        if (rim <= 0 || q.y < 0) continue;
        float g = saturate(dot(N, normalize(q / sqrt(d2) + V)));
        road += _ChumLightColor[j].rgb * (rim * rim / (d2 + 0.3) * (pow(g, 220) * 14 + pow(g, 30) * 0.5) * (0.1 + 0.9 * fresnel));
    }
#endif

    // Thin crests let the light through, greenest when the sun stands behind them.
    float crest = saturate((P.y * 0.9 + 0.15) * shore);
    half3 lift = _ChumWaterGlow.rgb / max(_ChumWaterAbsorb.rgb, 0.05);
    half against = pow(saturate(dot(I, normalize(float3(L.x, 0.12, L.z)))), 3) * saturate(1 - big.y * 0.6);
    half3 body = lift * (0.22 * crest + 2.6 * against * crest + 0.5 * saturate(dot(big.xz, I.xz) * 2) * crest) * (0.4 + 0.6 * shade);

    // Films a finger deep hardly mirror: the edge melts into the sand instead of ending in a line.
    half thin = saturate(depth * 9);
    fresnel *= 0.25 + 0.75 * thin; road *= thin;

    // ---- foam: along the shore in sets, at the foot of rocks, on breaking crests
    half4 noise = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, P.xz * 0.045 + CHUM_TIME * 0.003);
    half2 warp = (noise.rg - 0.5) * 0.35;
    float out_ = -ground.y;                                     // metres to the waterline
    float set = frac(out_ * -0.085 + noise.r * 0.9 - CHUM_TIME * 0.045 * -1);
    float edge = exp(-depth * 11) * 1.05;
    float roll = pow(set, 5) * smoothstep(15, 1.5, out_) * smoothstep(0.10, 0.40, depth) * saturate(1.5 - depth * 0.55) * smoothstep(0.36, 0.50, noise.g);
    float wall = exp(-max(out_, 0) * 0.75) * saturate(depth * 0.6 - 0.4) * (0.55 + 0.45 * sin(CHUM_TIME * 0.9 + noise.g * 9));
    // Breaking crests: thick at the lip, a torn net behind it, and in a storm long streaks that the wind draws down the backs of the waves.
    float white = smoothstep(_ChumRipple.y + 0.05 * storm, _ChumRipple.y + 0.41, pinch + (noise.r - 0.5) * 0.24) * (0.25 + 0.80 * _ChumRipple.z) * shore;
    if (_ChumRipple.z > 0.05)
    {
        half torn = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, float2(dot(i.rest, float2(_ChumWind.y, -_ChumWind.x)) * 0.16, dot(i.rest, _ChumWind.xy) * 0.021), 0).r;
        white = max(white, _ChumRipple.z * saturate(torn * 1.5 - 0.60 + pinch * 1.0) * 0.52 * shore);
    }
    float amount = saturate(max(max(edge, roll * 0.95) * _Foam.y, max(wall * _Foam.y, white * _Foam.x)));
    half foam = amount > 0.01 ? ChumFoamCover(P.xz, amount, warp) * saturate(depth * 90) : 0;
    foam = max(foam * saturate(1.25 - dist * 0.0012), saturate(splash * 0.55));

    half3 dry = 0.86 * (sun * saturate(dot(big, L) * 0.8 + 0.2) * shade + day * (1 + 0.5 * storm) + ChumFlashOn(big, V) * 0.32) * (0.70 + 0.36 * noise.b);
    half4 slick = 0;
    UNITY_BRANCH
    if (_ChumBloodCount.x > 0) { slick = ChumSlick(P, I, dist); dry *= lerp(1, half3(1, 0.34, 0.32), slick.a * 0.8); }
    half3 c = mirror * fresnel + road + body * (1 - slick.a);
    half passing = 1 - fresnel;

    ChumMedium(P, P.y - 1e-3, through, add);
#if defined(CHUM_DESKTOP)
    float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
    // Water shifts a thing by a quarter of its depth, not of the way the eye looks through to reach it: a jaw just under the surface,
    // seen from just above, keeps its teeth. Nothing that stands in the air next to the water is smeared across it.
    float plain = SampleSceneDepth(uv), far = LinearEyeDepth(plain, _ZBufferParams), sunk = clamp((far - i.positionCS.w) * saturate(0.06 - I.y * 1.1), 0, 1.2);
    float2 bend = mul((float3x3)UNITY_MATRIX_V, N - big * 0.4 - float3(0, 0.6, 0)).xy * (0.16 * sunk / max(far, 0.25)) * float2(1, _ScreenParams.x / _ScreenParams.y);
    float2 bent = clamp(uv + clamp(bend, -0.022, 0.022), 0.001, 0.999);
    float raw = SampleSceneDepth(bent);
    if (LinearEyeDepth(raw, _ZBufferParams) < i.positionCS.w) { bent = uv; raw = plain; }
    half3 seen = SampleSceneColor(bent);
    // Whatever lies under water brings its own murk along. What stands in the air behind a swell does not, and neither does the sky:
    // the water between hides them, or the swell would be a pane of glass with a second horizon in it.
    float reach = dist * LinearEyeDepth(raw, _ZBufferParams) / i.positionCS.w, extra = max(reach - dist - max(-I.y, 0) * (reach - dist) * 1.5, 0);
    float3 Q = _WorldSpaceCameraPos + I * reach;
    float sunkBy = ChumWaveOffset(Q.xz, shore, 0).y + ChumSwell(Q.xz) - Q.y; half air = smoothstep(0.0, 0.15, -sunkBy), high = saturate(_WorldSpaceCameraPos.y - P.y);
    // From just above the water one looks along it, not into it: there it swallows a thing sooner than from a deck. Out at sea no bright
    // bed throws light back up, so whatever reaches down fades faster than it would over a reef.
    half veil = raw < 1e-6 ? smoothstep(-0.003, 0.0, I.y) : 1 - exp(-extra * (lerp(0.5, 0.10, high) + 1.6 * air));
    // Pale things fade first; a dark shape stays a dark shape.
    half3 deep = ChumDeep(-0.66, 0) * through + add; half sink = 1 - exp(-max(sunkBy, 0) * lerp(3.0, 0.9 * saturate(depth * 0.1 - 0.5), high));
    seen = lerp(seen, deep, veil); seen = lerp(seen, min(seen, deep), sink); seen = lerp(seen, add, slick.a) + slick.rgb * through;
    c = lerp(c + seen * (passing / max(through, 0.05)), dry, foam);
    // The haze between here and the eye is already in what the opaque texture holds.
    return half4(ChumFinish(c * through + add - add * passing * (1 - foam)), 0);
#else
    // Quest has no picture of what is behind, so the line of sight decides: only a swell that stands as high as the horizon is looked at level.
    half veil = smoothstep(-0.045, 0.0, I.y);
    c = lerp(c + (ChumDeep(-0.66, 0) * (veil * (1 - slick.a)) + slick.rgb) * passing, dry, foam);
    half keep = passing * (1 - foam) * (1 - veil) * (1 - slick.a);
    return half4(ChumFinish(c * through + add * (1 - keep)), keep);
#endif
}
#endif
