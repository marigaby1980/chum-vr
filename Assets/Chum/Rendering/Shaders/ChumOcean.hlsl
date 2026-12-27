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
    P = float3(P.x, 0, P.z) + ChumWaveOffset(P.xz, shore, i.uv.x);
    o.positionWS = float4(P, shore);
    o.positionCS = TransformWorldToHClip(P);
    return o;
}

struct Ripple { float2 slope; float lost; };

/// Wind ripples in three sizes. What a mip level has averaged away comes back as roughness, so glitter widens with distance.
Ripple ChumRipples(float2 xz, float strength)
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
        float2 lean = i == 0 ? float2(0.94, 0.34) : i == 1 ? float2(0.97, -0.24) : float2(0.88, -0.47);
        float2 q = float2(p.x * lean.x - p.y * lean.y, p.x * lean.y + p.y * lean.x) * kind[i].x;
        half4 s = SAMPLE_TEXTURE2D(_ChumRipples, sampler_TrilinearRepeat_Aniso8, q - float2(0.03 * i, kind[i].y * kind[i].x) * t);
        float2 g = (s.rg * 2 - 1) * 0.8 * kind[i].z;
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
    Ripple r = ChumRipples(i.rest, _ChumRipple.x * lerp(0.45, 1, saturate(depth * 0.35)));
    float3 N = normalize(big + float3(-r.slope.x, 0, -r.slope.y));
    float variance = lost + r.lost + 0.0012;

    float3 L = _MainLightPosition.xyz;
    half3 sun = _MainLightColor.rgb;
    half shade = ChumShadow(P);
    half3 day = ChumAmbient(half3(0, 1, 0));

    half3 through, add;
    UNITY_BRANCH
    if (!front)
    {
        ChumMedium(P, P.y, through, add);
        // ------------------------------------------------ from below: a round window on the sky, a dark mirror outside it
        float3 n = -N;
        if (dot(n, V) < 0.02) n = normalize(n + V * (0.02 - dot(n, V)));
        float ci = saturate(dot(n, V)), k = 1 - 1.777 * (1 - ci * ci);
        half fresnel = 1;
        half3 window = 0;
        if (k > 0)
        {
            float ct = sqrt(k);
            float3 T = normalize(1.333 * I + (1.333 * ci - ct) * n);
            float a = (1.333 * ci - ct) / (1.333 * ci + ct), b = (ci - 1.333 * ct) / (ci + 1.333 * ct);
            fresnel = saturate(0.5 * (a * a + b * b));
            window = ChumHeaven(float3(T.x, max(T.y, 0.01), T.z), 1.5);
            float hot = saturate(dot(T, L));
            window += sun * (pow(hot, 700) * 30 + pow(hot, 60) * 0.9 + pow(hot, 9) * 0.10);
        #if defined(CHUM_DESKTOP)
            // What stands above the water shows through the window, bent.
            float2 uv = GetNormalizedScreenSpaceUV(i.positionCS) + mul((float3x3)UNITY_MATRIX_V, N - float3(0, 1, 0)).xy * float2(0.10, 0.10);
            float behind = SampleSceneDepth(uv);
            if (behind > 1e-6 && LinearEyeDepth(behind, _ZBufferParams) > i.positionCS.w) window = max(SampleSceneColor(uv) - add, 0) / max(through, 0.02);
        #endif
        }
        float3 M = reflect(I, n);
        half3 mirror = ChumDeep(min(M.y, -0.05), 0) * 0.9 + _ChumWaterGlow.rgb * 1.5;
        // Light caught in the ripples themselves keeps the ceiling alive even where it only mirrors.
        half3 body = day * half3(0.02, 0.10, 0.11) * saturate(0.5 + big.y * 0.5) * (1 + 3 * saturate(P.y * 0.6)) + sun * half3(0.01, 0.05, 0.05) * pow(saturate(dot(I, L) * 0.5 + 0.5), 4) * shade;
        half3 c = lerp(window, mirror, fresnel) + body;
        half scum = ChumFoamCover(P.xz, saturate(_Foam.x * smoothstep(_ChumRipple.y, _ChumRipple.y + 0.4, pinch) * _ChumRipple.z), 0);
        c = lerp(c, day * 0.35, scum * 0.7);
        return half4(ChumFinish(c * through + add), 0);
    }

    // ---------------------------------------------------- from above
    if (dot(N, V) < 0.03) N = normalize(N + V * (0.03 - dot(N, V)));
    float nv = saturate(dot(N, V)), sigma = sqrt(variance);
    // Rough water mirrors less at a glance than a flat sheet would (Bruneton 2010).
    half fresnel = 0.02 + 0.98 * pow(1 - nv, 5 * exp(-2.69 * sigma)) / (1 + 22.7 * pow(sigma, 1.5));

    // We mostly see the faces that lean towards us, and those mirror the sky higher up: that is why the sea is darker than the horizon.
    float3 R = reflect(I, N);
    R.y = abs(R.y) + sigma * 0.9 * saturate(1 - nv * 2);
    R = normalize(R);
    half3 mirror = ChumHeaven(R, saturate(sigma * 9) * 4 + 0.5) + ChumFlashGlow(R);

    // The sun's road: every ripple that happens to face half way.
    float3 H = normalize(L + V);
    float nh = saturate(dot(N, H)), alpha2 = max(variance * 1.7, 0.00045), dd = nh * nh * (alpha2 - 1) + 1;
    float vis = 0.25 / max(nv * saturate(dot(N, L)) + 0.08, 0.08);
    half glint = min(alpha2 * INV_PI / (dd * dd) * vis, 900) * (0.02 + 0.98 * pow(1 - saturate(dot(V, H)), 5)) * saturate(dot(N, L) * 8);
    half3 road = sun * (glint * shade);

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
    float roll = pow(set, 5) * smoothstep(15, 1.5, out_) * smoothstep(0.0, 0.35, shore - 0.05) * saturate(1.5 - depth * 0.55);
    float wall = exp(-max(out_, 0) * 0.75) * saturate(depth * 0.6 - 0.4) * (0.55 + 0.45 * sin(CHUM_TIME * 0.9 + noise.g * 9));
    float white = smoothstep(_ChumRipple.y, _ChumRipple.y + 0.34, pinch + (noise.r - 0.5) * 0.12) * (0.25 + 0.9 * _ChumRipple.z) * shore;
    float amount = saturate(max(max(edge, roll * 0.95) * _Foam.y, max(wall * _Foam.y, white * _Foam.x)));
    half foam = amount > 0.01 ? ChumFoamCover(P.xz, amount, warp) * saturate(depth * 30) : 0;
    foam *= saturate(1.25 - dist * 0.0012);

    half3 dry = 0.86 * (sun * saturate(dot(big, L) * 0.8 + 0.2) * shade + day);
    half3 c = mirror * fresnel + road + body;
    half passing = 1 - fresnel;

    ChumMedium(P, P.y - 1e-3, through, add);
#if defined(CHUM_DESKTOP)
    float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
    float2 bend = mul((float3x3)UNITY_MATRIX_V, N - big * 0.4 - float3(0, 0.6, 0)).xy * (0.42 * saturate(depth * 0.7) / (1 + dist * 0.35));
    float2 bent = clamp(uv + bend, 0.001, 0.999);
    if (LinearEyeDepth(SampleSceneDepth(bent), _ZBufferParams) < i.positionCS.w) bent = uv;
    c = lerp(c + SampleSceneColor(bent) * (passing / max(through, 0.05)), dry, foam);
    // The haze between here and the eye is already in what the opaque texture holds.
    return half4(ChumFinish(c * through + add - add * passing * (1 - foam)), 0);
#else
    c = lerp(c, dry, foam);
    half keep = passing * (1 - foam);
    return half4(ChumFinish(c * through + add * (1 - keep)), keep);
#endif
}
#endif
