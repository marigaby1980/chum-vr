// Apes, monsters and the pieces they come apart into. Wounds, fur, blood and wetness are painted on in bind-pose space,
// which the importer stores in TEXCOORD1, so they stay put while the body bends.
#ifndef CHUM_CREATURE_INCLUDED
#define CHUM_CREATURE_INCLUDED
#include "ChumWaves.hlsl"

TEXTURE2D(_AlbedoTex); TEXTURE2D(_NormalTex); TEXTURE2D(_MaskTex); TEXTURE2D(_GlowTex);
SAMPLER(sampler_AlbedoTex);
TEXTURE2D_ARRAY(_PropA); TEXTURE2D_ARRAY(_PropN);
#define FLESH 14

CBUFFER_START(UnityPerMaterial)
    float4 _Fur;            // colour, 1 = has fur
    float4 _Look;           // eye glow, gland glow, wetness, blood
    float4 _Look2;          // flush, stripped to the bone, seconds, wound count
    float4 _GlowTint;
    float4 _Body;           // radius of the trunk in bind space
    float4 _Wound0, _Wound1, _Wound2, _Wound3, _Wound4, _Wound5, _Wound6, _Wound7;   // place in bind space, radius
    float4 _WoundAge0, _WoundAge1;                                                   // seconds since each was made
CBUFFER_END

#if defined(CHUM_GORE)
UNITY_INSTANCING_BUFFER_START(Chunks)
    UNITY_DEFINE_INSTANCED_PROP(float4, _Chunk)     // fur colour, how bloody
UNITY_INSTANCING_BUFFER_END(Chunks)
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    float3 bind : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float4 positionWS : TEXCOORD0;  // w = height of the water here
    float2 uv : TEXCOORD1;
    float3 bind : TEXCOORD2;
    half3 normalWS : TEXCOORD3;
    half4 tangentWS : TEXCOORD4;
#if defined(CHUM_QUEST)
    half3 through : TEXCOORD5;
    half3 add : TEXCOORD6;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings CreatureVert(Attributes i)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 P = TransformObjectToWorld(i.positionOS.xyz);
    float water = P.y < 6 ? ChumWaterHeight(P.xz) : 0;
    o.positionWS = float4(P, water);
    o.positionCS = TransformWorldToHClip(P);
    o.uv = i.uv; o.bind = i.bind;
    o.normalWS = TransformObjectToWorldNormal(i.normalOS);
    o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w);
#if defined(CHUM_QUEST)
    ChumMedium(P, water, o.through, o.add);
#endif
    return o;
}

/// How far inside the nearest wound, in body radii (below 0: outside). fresh: 1 just now, 0 minutes ago. around: blood on the hide round it.
float ChumWounds(float3 p, half ragged, out half fresh, out half around)
{
    float4 w[8] = { _Wound0, _Wound1, _Wound2, _Wound3, _Wound4, _Wound5, _Wound6, _Wound7 };
    float age[8] = { _WoundAge0.x, _WoundAge0.y, _WoundAge0.z, _WoundAge0.w, _WoundAge1.x, _WoundAge1.y, _WoundAge1.z, _WoundAge1.w };
    float inside = -1; fresh = 0; around = 0;
    int n = (int)_Look2.w;
    for (int i = 0; i < n; i++)
    {
        float d = length(p - w[i].xyz) / max(w[i].w, 1e-3) + (ragged - 0.5) * 0.7, k = (1 - d) * 0.5;
        half young = exp(-age[i] / 45);
        fresh = max(fresh, saturate(1.6 - d) * young);
        inside = max(inside, k);
        around = max(around, saturate((1.9 - d) * 0.8) * exp(-age[i] / 120));
    }
    return inside;
}

/// How far inside an opening where a butcher has cut the hide away, in body radii. Openings sit in a row along each flank, are cut one after
/// the other and grow with every stage; between them, on the back and on the belly the hide stays.
float ChumFlensed(float3 q, half cut, half ragged)
{
    float side = q.x > 0 ? 0.0 : 0.55, z = (-q.z - 0.75) / 1.9 + side, k = max(floor(z), 0), about = atan2(abs(q.x), q.y) - 1.35;
    float h = ChumHash(float2(k + 3, side * 9 + 2)), size = saturate(cut * 2.0 - 0.30 * k - 0.18 * h);
    float2 g = float2((z - k - 0.5) * 1.9 + (h - 0.5) * 0.3, about + (h - 0.5) * 0.35), wide = float2(0.22 + 0.62 * size, 0.22 + 0.46 * size);
    g.x += g.y * 0.35;                                          // the knife goes in at a slant
    float2 d = abs(g) - wide + 0.24;
    float inside = 0.24 - length(max(d, 0)) - min(max(d.x, d.y), 0) + (ragged - 0.5) * 0.26;
    return size > 0.01 ? inside : -1;
}

/// Turns a height (metres) into a tilt of the normal, with nothing but the picture's own derivatives.
half3 ChumBump(half3 n, float3 P, float high)
{
    float3 px = ddx(P), py = ddy(P), a = cross(py, n), b = cross(n, px); float det = dot(px, a);
    return normalize(abs(det) * n - (det < 0 ? -1 : 1) * (ddx(high) * a + ddy(high) * b));
}

/// Down along the skin and across it, as steps in bind space per metre, however the body is bent or turned.
void ChumDownhill(float3 P, float3 q, half3 n, out float3 down, out float3 across)
{
    float3 px = ddx(P), py = ddy(P), qx = ddx(q), qy = ddy(q), T = float3(n.x * n.y, n.y * n.y - 1, n.z * n.y), S = cross(n, T);
    float a = dot(px, px), b = dot(px, py), c = dot(py, py), k = 1 / max(a * c - b * b, 1e-16);
    float u = dot(px, T), v = dot(py, T); down = (qx * (c * u - b * v) + qy * (a * v - b * u)) * k;
    u = dot(px, S); v = dot(py, S); across = (qx * (c * u - b * v) + qy * (a * v - b * u)) * k;
}

half4 CreatureFrag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    half4 a = SAMPLE_TEXTURE2D(_AlbedoTex, sampler_TrilinearRepeat_Aniso8, i.uv);
    UNITY_BRANCH
    if (_Fur.w > 0.5)
    {
        // From a few metres on strands turn to speckle: half way to the mean colour of the coat keeps it fur.
        half calm = 0.5 * saturate((distance(i.positionWS.xyz, _WorldSpaceCameraPos) - 2) / 2.5) * a.a;
        a.rgb = lerp(a.rgb, SAMPLE_TEXTURE2D_LOD(_AlbedoTex, sampler_TrilinearRepeat_Aniso8, i.uv, 5).rgb, calm);
    }
    half4 m = SAMPLE_TEXTURE2D(_MaskTex, sampler_TrilinearRepeat_Aniso8, i.uv);
    half3 t = SAMPLE_TEXTURE2D(_NormalTex, sampler_TrilinearRepeat_Aniso8, i.uv).rgb * 2 - 1;
    float3 P = i.positionWS.xyz, V = GetWorldSpaceNormalizeViewDir(P);
    half3 n = normalize(i.normalWS);
    float3 q = i.bind * 1.0;
    half4 noise = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, i.uv * 7 + q.xy);

    float4 fur = _Fur; float4 look = _Look; half fleshy = 0;
#if defined(CHUM_GORE)
    float4 chunk = UNITY_ACCESS_INSTANCED_PROP(Chunks, _Chunk);
    fur.rgb = chunk.rgb; look.w = max(look.w, chunk.a);
#endif
    half hair = a.a * fur.w;
    ChumSurface s = (ChumSurface)0;
    s.albedo = lerp(a.rgb, a.rgb * fur.rgb * 2.1, hair);
    s.metallic = m.r; s.occlusion = m.g; s.smoothness = m.a;
    s.translucency = m.b * 0.32 * (1 - hair);

    // ---- cut or torn open: hide, a pale rim of fat, dark striped muscle, ribs
    half fresh = 0, around = 0, raw = 0, running = 0; float high = 0;
    UNITY_BRANCH
    if (_Look2.y > 0.01 || _Look2.w > 0.5)
    {
        float size = max(_Body.x, 0.05); float3 b = i.bind / size;
        half ragged = noise.r * 0.65 + noise.b * 0.35;
        // Outlines wander on the scale of the body, not of the skin's grain: a wound seen from afar is one hole, not a rash.
        half4 broad = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(b.z * 0.31, atan2(b.x, b.y) * 0.27));
        float inside = ChumWounds(i.bind, broad.r * 0.7 + broad.g * 0.2 + ragged * 0.1, fresh, around), flensed = -1; half ribs = 0.55 * step(0.33, inside);
        if (_Look2.y > 0.01)
        {
            // A knife leaves a line that wanders a little, not a torn edge.
            half wander = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(b.z * 0.13, atan2(b.x, b.y) * 0.11)).r;
            flensed = ChumFlensed(b, _Look2.y, wander * 0.86 + noise.a * 0.14);
            // What runs out of an opening goes downhill in separate streams that get thinner on the way.
            float3 down, across; ChumDownhill(P, b, n, down, across);
            half source = 0;
            for (int k = 1; k <= 3; k++) { float way = 0.16 * k * k * size; source = max(source, saturate(ChumFlensed(b - down * way, _Look2.y, 0.5) * 14 + 0.5) * (1.12 - 0.27 * k)); }
            half2 thread = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(dot(b, normalize(across + 1e-5)) * 0.62, dot(b, normalize(down + 1e-5)) * 0.07)).rb;
            running = saturate((source - 0.16 - thread.x * 1.05) * 5) * saturate(source * 4);
            fresh = max(fresh, 0.75 * step(0, flensed));
            if (flensed > inside) { inside = flensed; ribs = saturate(_Look2.y * 2.6 - 0.55); }
        }
        raw = saturate(inside * 60 + 0.5);
        half fat = saturate((inside - 0.012) * 40) * saturate((0.070 + 0.05 * broad.g + 0.015 * noise.g - inside) * 26);
        // Muscle lies in slanting blocks with pale skin between them.
        float block = b.z * 3.6 + abs(frac(atan2(b.x, b.y) * 0.5) - 0.5) * 3.0 + (noise.g - 0.5) * 0.45, f = frac(block);
        half seam = saturate(1 - min(f, 1 - f) * 11);
        half fibre = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(block * 0.55, atan2(b.x, b.y) * 0.16)).g;
        half3 meat = lerp(half3(0.040, 0.0025, 0.003), half3(0.165, 0.011, 0.010), saturate(fibre * 1.7 - 0.35)) * (0.70 + 0.6 * noise.a);
        meat = lerp(meat, half3(0.42, 0.17, 0.12), seam * 0.6);
        // Ribs: pale bars round the body, and between them the dark of the inside.
        float along = frac(b.z * 4.3 - 0.55 * atan2(abs(b.x), b.y) + 0.10 * broad.b) - 0.5; half bar = saturate((0.17 + 0.09 * broad.r - abs(along)) * 13), hollow = saturate((inside - 0.17 - 0.09 * noise.g) * 12) * ribs;
        half3 bone = lerp(half3(0.70, 0.56, 0.38), half3(0.30, 0.020, 0.016), saturate(noise.b * 1.6 + abs(along) * 4.2 - 1.05)) * (0.8 + 0.3 * noise.a);
        meat = lerp(meat, lerp(half3(0.030, 0.0015, 0.002), bone, bar), hollow);
        meat = lerp(meat, lerp(half3(0.74, 0.50, 0.34), half3(0.60, 0.22, 0.16), noise.r * 0.45), fat);
        meat *= lerp(0.45, 1, saturate((inside - 0.004) * 60));     // the shadow under the cut edge
        meat = lerp(meat * half3(0.55, 0.40, 0.40), meat, max(fresh, hollow * 0.5));
        s.albedo = lerp(s.albedo, meat, raw);
        s.smoothness = lerp(s.smoothness, lerp(0.62 + 0.22 * noise.r, 0.50, max(fat, hollow * bar)) * lerp(0.6, 1, fresh), raw);
        t = lerp(t, half3(0, 0, 1), raw * 0.85); s.metallic *= 1 - raw; hair *= 1 - raw;
        s.occlusion *= lerp(1, lerp(0.85, 0.30 + 0.55 * bar, hollow), raw); s.translucency = max(s.translucency * (1 - raw), 0.22 * raw * (1 - hollow));
        // The hide stands proud, the fat slopes down, ribs are round.
        high = size * (0.055 * (1 - smoothstep(-0.03, 0.15, inside)) + raw * (0.010 * fibre - 0.012 * seam + hollow * (0.050 * sqrt(saturate(1 - ChumSq(along / 0.23))) - 0.045)) - 0.010 * smoothstep(-0.10, 0.0, inside) * (1 - raw));
        n = ChumBump(n, P, high);
    }
    s.normal = normalize(mul(t, ChumFrame(n, half4(normalize(i.tangentWS.xyz), i.tangentWS.w))));

    // ---- blood and water on top
    float over = P.y - i.positionWS.w;
    half wet = max(look.z, max(saturate(1 - over * 2.5), saturate(_ChumTime.z * 2.5 - 1) * 0.7));
    half blood = look.w * lerp(0.6, 1, saturate(fur.w)) * (_Look2.y > 0.01 ? 0.45 : 1) + 0.55 * around;     // hide sheds it, fur soaks it up
    // It runs: long streaks down the flanks, so that hide always shows between them.
    half run = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.bind.z * 1.3, i.bind.y * 0.30 + i.bind.x * 0.2)).r;
    half k = saturate((blood * 1.05 - run * 0.95 - noise.a * 0.30 + 0.04) * 4) * saturate(blood * 4) * (over < -0.3 ? 0.35 : 1) * (1 - raw * 0.75);
    k = max(k, running * (1 - 0.65 * raw));
#if defined(CHUM_GORE)
    // On a loose piece bone and fat keep some of their paleness, or it is one red lump.
    k *= 1 - 0.55 * saturate(ChumLum(a.rgb) * 3 - 0.75) * (1 - hair);
#endif
    half3 gore = lerp(half3(0.33, 0.006, 0.008), half3(0.085, 0.003, 0.004), saturate(k * 1.2 - 0.35 + noise.g * 0.4));
    s.albedo *= 1 - wet * lerp(0.12, 0.45, hair) * (1 - raw);
    s.albedo = lerp(s.albedo, gore, k * 0.92);
    s.smoothness = lerp(lerp(s.smoothness, lerp(s.smoothness, 0.86, lerp(0.34 + 0.22 * noise.r, 0.40, hair)), wet * (1 - raw)), 0.52 + 0.30 * noise.r, k);
    s.metallic *= 1 - k;

    half4 e = SAMPLE_TEXTURE2D(_GlowTex, sampler_TrilinearRepeat_Aniso8, i.uv);
    // Glow map alpha: 1 = eye, 0 = gland (lure, gill sacs).
    s.emission = e.rgb * _GlowTint.rgb * lerp(look.y * 2.8, look.x * 3.0, e.a) + half3(0.9, 0.10, 0.06) * (_Look2.x * (0.15 + 0.5 * pow(saturate(1 - saturate(dot(s.normal, V))), 2)));

    half3 c = ChumLight(s, P, V, i.positionWS.w);
#if defined(CHUM_GORE)
    c += ChumRaw(s.albedo, s.normal, -over) * (1 - hair * (1 - k));
#else
    c += ChumRaw(s.albedo, s.normal, -over) * max(raw, k);
#endif
    // Fur catches the light at its edge; so does wet hide.
    half rim = pow(saturate(1 - saturate(dot(n, V))), 3.2);
    half3 halo = ChumAmbient(lerp(n, half3(-V), 0.5)) + _MainLightColor.rgb * (0.30 * saturate(dot(n, _MainLightPosition.xyz) * 0.5 + 0.5) * saturate(0.55 - dot(V, _MainLightPosition.xyz) * 0.6)) * step(0, over);
    c += halo * rim * lerp(0.10 * wet, 0.62, hair * (1 - 0.6 * wet)) * lerp(0.5, s.albedo * 2.2 + 0.05, hair) * s.occlusion;
#if defined(CHUM_QUEST)
    c = c * i.through + i.add;
#else
    half3 through, add;
    ChumMedium(P, i.positionWS.w, through, add);
    c = c * through + add;
#endif
    return half4(ChumFinish(c), 1);
}

struct DepthVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthVaryings CreatureShadowVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = ChumShadowClip(TransformObjectToWorld(i.positionOS.xyz), TransformObjectToWorldNormal(i.normalOS));
    return o;
}

DepthVaryings CreatureDepthVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
    return o;
}

half4 CreatureDepthFrag(DepthVaryings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return 0; }
#endif
