// Apes, monsters and the pieces they come apart into. Wounds, fur, blood and wetness are painted on in bind-pose space,
// which the importer stores in TEXCOORD1, so they stay put while the body bends.
#ifndef CHUM_CREATURE_INCLUDED
#define CHUM_CREATURE_INCLUDED
#include "ChumWaves.hlsl"

TEXTURE2D(_AlbedoTex); TEXTURE2D(_NormalTex); TEXTURE2D(_MaskTex); TEXTURE2D(_GlowTex);
SAMPLER(sampler_AlbedoTex);
TEXTURE2D_ARRAY(_PropA); TEXTURE2D_ARRAY(_PropN);
#define FLESH 14
#if defined(CHUM_CARCASS)
TEXTURE2D(_ChumHide);
#endif

CBUFFER_START(UnityPerMaterial)
    float4 _Fur;            // colour, 1 = has fur
    float4 _Look;           // eye glow, gland glow, wetness, blood
    float4 _Look2;          // flush, stripped to the bone, seconds, wound count
    float4 _GlowTint;
    float4 _Body;           // radius of the trunk in bind space, tiles of scales round it
    float4 _Wound0, _Wound1, _Wound2, _Wound3, _Wound4, _Wound5, _Wound6, _Wound7;   // place in bind space, radius
    float4 _WoundAge0, _WoundAge1;                                                   // seconds since each was made
CBUFFER_END

#if defined(CHUM_GORE)
UNITY_INSTANCING_BUFFER_START(Chunks)
    UNITY_DEFINE_INSTANCED_PROP(float4, _Chunk)     // fur colour, how bloody
    UNITY_DEFINE_INSTANCED_PROP(float4, _Hinge)     // a loose arm or leg: its elbow or knee, seen from its root; how far to both sides of that it bends, 0 = not at all
    UNITY_DEFINE_INSTANCED_PROP(float4, _Bend)      // the turn of what lies beyond it, a quaternion
UNITY_INSTANCING_BUFFER_END(Chunks)
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    float3 bind : TEXCOORD1;
#if defined(CHUM_CARCASS)
    half4 cut : COLOR;              // what this is (cuts.py), light that gets in, blood, 1 = scales
#endif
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
#if defined(CHUM_CARCASS)
    half4 cut : TEXCOORD7;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

float3 ChumTurn(float4 q, float3 v) { float3 t = 2 * cross(q.xyz, v); return v + q.w * t + cross(q.xyz, t); }

/// An arm or a leg is one skin over its elbow or knee: on the way past the joint the turn grows from none to all of it. Does nothing to anything else.
void ChumBend(inout Attributes i)
{
#if defined(CHUM_GORE)
    float4 hinge = UNITY_ACCESS_INSTANCED_PROP(Chunks, _Hinge), bend = UNITY_ACCESS_INSTANCED_PROP(Chunks, _Bend); float3 beyond = i.positionOS.xyz - hinge.xyz;
    float share = hinge.w > 0 ? smoothstep(-1, 1, dot(beyond, hinge.xyz) * rsqrt(max(dot(hinge.xyz, hinge.xyz), 1e-8)) / max(hinge.w, 1e-4)) : 0;
    float4 q = normalize(float4(bend.xyz * share, lerp(1, bend.w, share)));
    i.positionOS.xyz = hinge.xyz + ChumTurn(q, beyond); i.normalOS = ChumTurn(q, i.normalOS); i.tangentOS.xyz = ChumTurn(q, i.tangentOS.xyz);
#endif
}

Varyings CreatureVert(Attributes i)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); ChumBend(i);
    float3 P = TransformObjectToWorld(i.positionOS.xyz);
    float water = P.y < 6 ? ChumWaterHeight(P.xz) : 0;
    o.positionWS = float4(P, water);
    o.positionCS = TransformWorldToHClip(P);
    o.uv = i.uv; o.bind = i.bind;
#if defined(CHUM_CARCASS)
    o.cut = i.cut;
#endif
    o.normalWS = TransformObjectToWorldNormal(i.normalOS);
    o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w);
#if defined(CHUM_QUEST)
    ChumMedium(P, water, o.through, o.add);
#endif
    return o;
}

/// How the skin round this pixel lies in the world and in bind space, from the picture's own derivatives. Taken once, outside every branch.
struct ChumSkin { float3 px, py, qx, qy; };

/// A step along the skin (world) as a step in bind space, however the body is bent, turned or scaled.
float3 ChumToBind(ChumSkin k, float3 along)
{
    float a = dot(k.px, k.px), b = dot(k.px, k.py), c = dot(k.py, k.py), u = dot(k.px, along), v = dot(k.py, along);
    return (k.qx * (c * u - b * v) + k.qy * (a * v - b * u)) / max(a * c - b * b, 1e-16);
}

/// Tilts a normal by a slope given in the directions of a picture's u and v.
half3 ChumTilt(half3 n, ChumSkin k, float2 ux, float2 uy, half2 slope)
{
    float3 a = cross(k.py, n), b = cross(n, k.px), T = a * ux.x + b * uy.x, B = a * ux.y + b * uy.y;
    return normalize(n + (T * slope.x + B * slope.y) * rsqrt(max(max(dot(T, T), dot(B, B)), 1e-30)));
}

/// Blood that runs from a wound in strings: each has its own length, thins on the way and ends in a drop. q: across, down, in radii of the wound.
half ChumRuns(float2 q, float seed)
{
    float lane = q.x * 3.6 + 0.30 * sin(q.y * 2.3 + seed * 40), id = floor(lane), h = ChumHash(float2(id + 7, seed * 91 + 3)), reach = (0.7 + 2.9 * h * h) * saturate(1.25 - abs(id + 0.5) * 0.30);
    float x = lane - id - 0.5 + (h - 0.5) * 0.45, thin = 0.27 - 0.17 * saturate(q.y / max(reach, 0.1)), to = q.y - reach;
    float cord = min(thin - abs(x), -to * 2), drop = 0.19 - length(float2(x, to * (to > 0 ? 3.6 : 1.5))) - 9 * step(reach, 0.3);
    return saturate(max(cord, drop) * 11 + 0.5) * saturate(q.y * 6 + 1);
}

/// The wound this pixel looks into: a bowl under the hide, met by the eye's own ray, so that it is deep in both eyes at once.
struct ChumWound { half raw, deep, lit, fresh, around, run; half3 normal; float3 at; };

ChumWound ChumWounds(float3 p, float3 P, half3 n, half3 V, ChumSkin k, half ragged, half fine)
{
    float4 w[8] = { _Wound0, _Wound1, _Wound2, _Wound3, _Wound4, _Wound5, _Wound6, _Wound7 };
    float age[8] = { _WoundAge0.x, _WoundAge0.y, _WoundAge0.z, _WoundAge0.w, _WoundAge1.x, _WoundAge1.y, _WoundAge1.z, _WoundAge1.w };
    ChumWound o = (ChumWound)0; float best = -9; float4 it = 0;
    float3 T = normalize(cross(n, abs(n.y) < 0.9 ? half3(0, 1, 0) : half3(1, 0, 0))), S = cross(T, n), t = ChumToBind(k, T), s = ChumToBind(k, S), d3 = float3(n.x * n.y, n.y * n.y - 1, n.z * n.y);
    float3 down = normalize(ChumToBind(k, d3) + 1e-6), across = normalize(ChumToBind(k, cross(n, d3)) + 1e-6);
    int count = (int)_Look2.w;
    for (int i = 0; i < count; i++)
    {
        float3 r = p - w[i].xyz; float R = max(w[i].w, 1e-3), d = length(r) / R + (ragged - 0.5) * 0.75 + (fine - 0.5) * 0.10; half young = exp(-age[i] / 45);
        o.fresh = max(o.fresh, saturate(1.6 - d) * young); o.around = max(o.around, saturate((1.45 - d) * 1.4) * exp(-age[i] / 120));
        float2 q = float2(dot(r, across), dot(r, down)) / R;
        o.run = max(o.run, ChumRuns(float2(q.x, q.y - 0.45), frac(R * 57 + w[i].z)) * step(length(r), R * 4.5) * exp(-age[i] / 150));
        if (1 - d > best) { best = 1 - d; it = float4(w[i].xyz, R); }
    }
    o.raw = saturate(best * 26 + 0.5); o.normal = n; o.at = p;
    if (best < -0.05) return o;
    // Bowl: a ball of radius b whose lowest point lies D under the middle of the wound.
    float3 up = normalize(cross(s, t)); up *= dot(up, cross(k.qx, k.qy)) * dot(n, cross(k.px, k.py)) < 0 ? -1 : 1;
    float R = it.w, D = R * 0.62, b = (R * R + D * D) / (2 * D); float3 C = it.xyz + up * (b - D), v = -(t * dot(V, T) + s * dot(V, S)); v = normalize(v - up * (max(dot(V, n), 0.12) * length(t)));
    float3 c = p - up * dot(p - it.xyz, up) - C; float e = dot(c, v), far = -e + sqrt(max(e * e - dot(c, c) + b * b, 0)); float3 hit = c + v * far, m = -normalize(hit);
    o.deep = saturate((dot(-hit, up) - (b - D)) / D) * saturate(best * 5); o.at = hit + C;
    // The rim throws its shadow into it: follow the light back out and see whether it came in through the hole.
    float3 L = _MainLightPosition.xyz, l = normalize(t * dot(L, T) + s * dot(L, S) + up * (dot(L, n) * length(t))), h = o.at - it.xyz; float rise = dot(l, up); h += l * (max(-dot(h, up), 0) / max(rise, 0.05)); o.lit = saturate((0.86 - length(h) / R) * 5) * saturate(rise * 8);
    o.normal = normalize(T * dot(m, normalize(t)) + S * dot(m, normalize(s)) + n * max(dot(m, up), 0.05));
    return o;
}

#if defined(CHUM_CARCASS)
/// Everything under the hide. uv: metres, y along the fibres' width. what: the code of cuts.py. slope goes to ChumTilt with the same uv.
void ChumFlesh(float2 uv, float2 ux, float2 uy, half4 cut, out half3 colour, out half2 slope, out half smooth, out half thin)
{
    half what = cut.r; float2 f = uv.yx * 1.9, fx = ux.yx * 1.9, fy = uy.yx * 1.9;
    half4 n = SAMPLE_TEXTURE2D_GRAD(_ChumNoise, sampler_TrilinearRepeat, uv * 7, ux * 7, uy * 7), g = SAMPLE_TEXTURE2D_GRAD(_ChumNoise, sampler_TrilinearRepeat, uv * 23, ux * 23, uy * 23);
    half3 fibre = SAMPLE_TEXTURE2D_ARRAY_GRAD(_PropA, sampler_TrilinearRepeat, f, FLESH, fx, fy).rgb; half2 tilt = SAMPLE_TEXTURE2D_ARRAY_GRAD(_PropN, sampler_TrilinearRepeat, f, FLESH, fx, fy).yx * 2 - 1;
    half3 blood = lerp(half3(0.22, 0.004, 0.005), half3(0.055, 0.0015, 0.002), n.g);
    UNITY_BRANCH
    if (what < 0.68)
    {
        what += ((n.r - 0.5) * 0.050 + (g.g - 0.5) * 0.030) * saturate((what - 0.11) * 14);
        // Fat is a heap of small pale lobes with red threads in the clefts; muscle is dark, with a pale skin where it meets the fat.
        half lobe = saturate(lerp(g.b, n.b, 0.62) * 2.0 - 0.62), vein = saturate(1 - abs(n.g - 0.5) * 9) * saturate(g.r * 2.0 - 0.35);
        half3 fat = lerp(half3(0.40, 0.085, 0.050), lerp(half3(0.62, 0.44, 0.24), half3(0.56, 0.29, 0.19), n.r), saturate(lobe * 1.5)); fat = lerp(fat, half3(0.26, 0.012, 0.012), vein * 0.85);
        half3 meat = fibre * lerp(half3(0.20, 0.10, 0.12), half3(0.62, 0.34, 0.34), saturate(n.r * 1.5 - 0.25)); meat = lerp(meat, half3(0.40, 0.15, 0.11), saturate(1 - abs(n.r - 0.62) * 26) * 0.45);
        half isFat = saturate((what - 0.165) * 50) * saturate((0.425 - what) * 40), isMeat = saturate((what - 0.425) * 34), isSkin = saturate((0.128 - what) * 90);
        colour = lerp(half3(0.60, 0.42, 0.34), fat, isFat); colour = lerp(colour, half3(0.014, 0.026, 0.027), isSkin); colour = lerp(colour, meat, isMeat);
        slope = lerp(half2(g.b - 0.5, g.r - 0.5) * 1.3, tilt * 1.5 + half2(n.r - 0.5, n.g - 0.5) * 0.7, isMeat); smooth = lerp(lerp(0.40, 0.56, isFat), 0.60 + 0.22 * n.a, isMeat); thin = lerp(0.42, 0.16, isMeat);
    }
    else if (what < 0.80)
    {
        half grain = SAMPLE_TEXTURE2D_GRAD(_ChumNoise, sampler_TrilinearRepeat, uv * float2(46, 6), ux * float2(46, 6), uy * float2(46, 6)).r;
        colour = lerp(half3(0.56, 0.42, 0.25), half3(0.34, 0.15, 0.080), saturate(grain * 1.6 - 0.40)); colour = lerp(colour, half3(0.17, 0.010, 0.009), saturate(cut.b * 1.7 + n.r * 1.3 + g.g * 0.4 - 1.15)); slope = half2(grain - 0.5, g.g - 0.5) * 0.7; smooth = 0.55; thin = 0.12;
    }
    else if (what < 0.92)
    {
        half vein = saturate(1 - abs(n.r - 0.5) * 18), band = saturate(n.g * 1.8 - 0.5);
        colour = lerp(half3(0.64, 0.30, 0.25), half3(0.40, 0.11, 0.11), band); colour = lerp(colour, half3(0.16, 0.02, 0.045), vein * 0.7); slope = half2(n.r - 0.5, g.g - 0.5) * 0.8; smooth = 0.86; thin = 0.4;
    }
    else { colour = blood; slope = half2(n.r - 0.5, n.g - 0.5) * 0.25; smooth = 0.93; thin = 0.1; }
    // What has run over it, and what gathers where no light gets in.
    half wet = cut.r > 0.92 ? 0 : saturate((cut.b * 1.25 + n.r * 0.85 + (0.55 - cut.g) * 0.45 - 1.02) * 5);
    colour = lerp(colour, blood, wet * 0.88) * lerp(0.22, 1, saturate(cut.g * 1.25)); smooth = lerp(smooth, 0.88, wet); slope *= 1 - 0.5 * wet;
}
#endif

half4 CreatureFrag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    ChumSkin skin; skin.px = ddx(i.positionWS.xyz); skin.py = ddy(i.positionWS.xyz); skin.qx = ddx(i.bind); skin.qy = ddy(i.bind);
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

    // ---- torn open
    half fresh = 0, around = 0, raw = 0, running = 0, shine = 1;
#if defined(CHUM_CARCASS)
    // Close up the hide is scales, each lying over the next towards the tail, with pores between them; water stands on it in small puddles only.
    float2 ux = ddx(i.uv), uy = ddy(i.uv), turn = float2(_Body.y * INV_TWO_PI, -1 / (0.43 * _Body.x)); float rr = max(dot(i.bind.xy, i.bind.xy), 1e-5);
    float2 su = float2(atan2(i.bind.x, i.bind.y), i.bind.z) * turn, sx = float2((i.bind.y * skin.qx.x - i.bind.x * skin.qx.y) / rr, skin.qx.z) * turn, sy = float2((i.bind.y * skin.qy.x - i.bind.x * skin.qy.y) / rr, skin.qy.z) * turn;
    half4 scale = SAMPLE_TEXTURE2D_GRAD(_ChumHide, sampler_TrilinearRepeat, su, sx, sy); half scaly = i.cut.a, puddle = SAMPLE_TEXTURE2D_GRAD(_ChumNoise, sampler_TrilinearRepeat, su * 0.31, sx * 0.31, sy * 0.31).r;
    puddle = saturate((puddle + 0.10 * scale.b - 0.74) * 12); shine = 0.10 + 0.90 * puddle;
    s.albedo *= lerp(1, (0.58 + 0.84 * scale.a) * lerp(0.42, 1.06, scale.b), scaly); s.smoothness = lerp(s.smoothness, 0.27 + 0.10 * scale.a, scaly); s.occlusion *= lerp(1, 0.6 + 0.4 * scale.b, scaly);
    half2 slope = (scale.rg * 2 - 1) * scaly * (1 - 0.8 * puddle); t.xy *= lerp(1, 0.6, scaly);
    UNITY_BRANCH
    if (i.cut.r > 0.05)
    {
        half3 colour; half smooth, thin; ChumFlesh(i.uv, ux, uy, i.cut, colour, slope, smooth, thin);
        s.albedo = colour; s.smoothness = smooth; s.metallic = 0; s.occlusion = i.cut.g; s.translucency = thin * i.cut.g; raw = 1; fresh = 1; shine = 0; sx = ux; sy = uy;
    }
#endif
    UNITY_BRANCH
    if (_Look2.w > 0.5 && raw < 0.5)
    {
        // Outlines wander on the scale of the body, not of the skin's grain: a wound seen from afar is one hole, not a rash.
        float size = max(_Body.x, 0.05); float3 b = i.bind / size; half4 broad = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_TrilinearRepeat, float2(b.z * 0.31, atan2(b.x, b.y) * 0.27), 0);
        ChumWound w = ChumWounds(i.bind, P, n, V, skin, broad.r * 0.75 + broad.g * 0.25, noise.r * 0.6 + noise.a * 0.4); fresh = w.fresh; around = w.around; running = w.run * (1 - w.raw) * saturate((P.y - i.positionWS.w) * 3 + 0.5); raw = w.raw;
        // Torn skin, a thread of fat that is not everywhere, then dark meat that sinks into its own blood.
        float3 c = w.at / size; half4 grain = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_TrilinearRepeat, float2(c.z * 2.6 + c.y * 1.1, atan2(c.x, c.y) * 0.9), 0); half fibre = grain.g, lip = saturate(w.deep * 9), fat = saturate((w.deep - 0.02) * 30) * saturate((0.10 + 0.10 * broad.b - w.deep) * 14) * saturate(noise.r * 3 - 0.9);
        half3 meat = lerp(half3(0.030, 0.0015, 0.002), half3(0.20, 0.010, 0.009), saturate(fibre * 1.8 - 0.35)) * lerp(1.15, 0.30, saturate(w.deep * 1.25)); meat = lerp(meat * lerp(0.35, 1, lip), half3(0.56, 0.24, 0.17), fat * 0.7); meat = lerp(meat * half3(0.55, 0.40, 0.40), meat, fresh) * lerp(1, 0.16 + 0.84 * w.lit, saturate(w.deep * 6));
        s.albedo = lerp(s.albedo * (1 - 0.55 * around), meat, raw); s.smoothness = lerp(s.smoothness, (0.22 + 0.34 * noise.r * noise.r) * lerp(0.6, 1, fresh), raw); s.metallic *= 1 - raw; hair *= 1 - raw;
        s.occlusion *= lerp(1, lerp(0.80, 0.12, saturate(w.deep * 1.4)), raw); s.translucency *= 1 - raw; t = lerp(t, half3(0, 0, 1), raw * 0.85); n = normalize(lerp(n, w.normal + (grain.rgb - 0.5) * 1.5, raw));     // torn, not turned on a lathe: a smooth bowl mirrors the sun as a ball
    }
    s.normal = normalize(mul(t, ChumFrame(n, half4(normalize(i.tangentWS.xyz), i.tangentWS.w))));
#if defined(CHUM_CARCASS)
    s.normal = ChumTilt(s.normal, skin, sx, sy, slope);
#endif

    // ---- blood and water on top
    float over = P.y - i.positionWS.w;
    half wet = max(look.z, max(saturate(1 - over * 2.5), saturate(_ChumTime.z * 2.5 - 1) * 0.7)) * shine;
#if !defined(CHUM_CARCASS) && !defined(CHUM_GORE)
    // Bare hide: water stands in broad patches on what faces the sky and runs off the rest, or every wart throws a spark. Under water
    // there is no film at all and next to no shine. Eyes stay bright everywhere.
    half bare = saturate(1 - fur.w) * saturate((0.93 - m.a) * 25), sunk = saturate(-over * 3);
    half pond = saturate((SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.bind.z * 0.37 + i.bind.y * 0.11, i.bind.x * 0.43) / max(_Body.x, 0.12)).r - 0.46) * 6) * saturate(n.y * 1.5 + 0.15);
    s.smoothness *= lerp(1, lerp(lerp(0.66, 1, pond), 0.42, sunk), bare * (1 - raw)); wet *= lerp(1, lerp(0.30, 1, pond) * (1 - sunk), bare);
#endif
    wet *= 1 - 0.7 * hair * saturate(-over * 3);     // wet fur shines because water stands on it; in the water there is nothing to stand
    half blood = look.w * lerp(0.6, 1, saturate(fur.w)) + 0.55 * around;     // hide sheds it, fur soaks it up
    // It runs: long streaks down the flanks, so that hide always shows between them.
    half run = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.bind.z * 1.3, i.bind.y * 0.30 + i.bind.x * 0.2)).r;
    half k = saturate((blood * 1.05 - run * 0.95 - noise.a * 0.30 + 0.04) * 4) * saturate(blood * 4) * (over < -0.3 ? 0.35 : 1) * (1 - raw * 0.75);
#if defined(CHUM_CARCASS)
    // Here it comes from the openings, and gathers between the scales first.
    k = saturate((i.cut.b * 1.5 + 0.35 * (1 - scale.b) - noise.r * 0.75 - 0.18) * 4) * saturate(i.cut.b * 8) * (1 - raw);
#endif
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
    // Glow map alpha: 1 = eye, 0 = gland (lure, gill sacs). What lies between is the blur along a seam and belongs to the gland.
    e.a = smoothstep(0.70, 0.98, e.a);
    // A gland is hottest in its middle and lit by nothing but itself, least of all by the lamp that stands for it: or it is a white disc.
    half facing = saturate(dot(n, V)), gland = saturate(max(e.g, e.b) * 12 - 0.4) * (1 - e.a) * saturate(look.y * 4); s.albedo *= 1 - 0.95 * gland; s.translucency *= 1 - gland;
    s.emission = e.rgb * _GlowTint.rgb * lerp(look.y * 2.8 * lerp(0.10, 1.7, facing * facing * facing), look.x * 3.0, e.a) + half3(0.9, 0.10, 0.06) * (_Look2.x * (0.15 + 0.5 * pow(saturate(1 - saturate(dot(s.normal, V))), 2)));

#if defined(CHUM_CARCASS) || defined(CHUM_GORE)
    half3 c = ChumLight(s, P, V, i.positionWS.w);
#else
    // A flank that the sun only grazes shadows itself in steps, like a stack of paper: the shadow is looked up a finger's breadth outside the hide.
    half3 c = ChumLight(s, P + normalize(i.normalWS) * (bare * clamp(0.10 * _Body.x, 0.02, 0.05)), V, i.positionWS.w);
#endif
#if defined(CHUM_GORE)
    c += ChumRaw(s.albedo, s.normal, -over) * (1 - 0.2 * hair * (1 - k));     // its fur says whose arm it is, in the blue shade under water too
#else
    c += ChumRaw(s.albedo, s.normal, -over) * max(raw, k);
#endif
    // Fur catches the light at its edge; so does wet hide.
    half rim = pow(saturate(1 - saturate(dot(n, V))), 3.2);
    half3 halo = ChumAmbient(lerp(n, half3(-V), 0.5)) + _MainLightColor.rgb * (0.30 * saturate(dot(n, _MainLightPosition.xyz) * 0.5 + 0.5) * saturate(0.55 - dot(V, _MainLightPosition.xyz) * 0.6)) * step(0, over);
    c += halo * rim * lerp(0.10 * wet, 0.62, hair * (1 - 0.6 * wet)) * lerp(0.5, s.albedo * 2.2 + 0.05, hair) * s.occlusion;
    // A pale coat in full sun stops at four fifths of white, so that its strands stay visible.
    half lit = max(ChumLum(c), 1e-3), more = max(lit - 0.40, 0), pale = saturate(1.6 * min(fur.r, min(fur.g, fur.b)) / max(max(fur.r, max(fur.g, fur.b)), 1e-3) - 0.6);
    c *= lerp(1, (lit - more + more / (1 + more * 4.4)) / lit, hair * pale);
#if !defined(CHUM_GORE) && !defined(CHUM_CARCASS)
    // Eyes get used to the dark: your own hands, and whoever is next to you, can be read in the blackest night by a cold light from nowhere.
    c += s.albedo * half3(0.085, 0.115, 0.155) * (_ChumTime.w * fur.w * saturate(1.25 - 0.10 * distance(P, _WorldSpaceCameraPos)) * s.occlusion * (0.45 + 1.4 * ChumSq(1 - saturate(dot(s.normal, V)))));
#endif
#if !defined(CHUM_GORE)
    // From a deck or a beach one looks down on a monster through the mirror of the sky. Its pale rims, claws and teeth would come through and its dark
    // hide, which has the tone of deep water, would not: a drawing in neon. So hide under water is seen as one shape, darker than the sea round it.
    half shape = (1 - fur.w) * (1 - max(raw, k)) * smoothstep(0.35, 1.3, _WorldSpaceCameraPos.y - i.positionWS.w) * saturate(-over * 2.5);
    c = lerp(c, s.emission + (c - s.emission) * 0.2, shape);
#endif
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
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); ChumBend(i);
    o.positionCS = ChumShadowClip(TransformObjectToWorld(i.positionOS.xyz), TransformObjectToWorldNormal(i.normalOS));
    return o;
}

DepthVaryings CreatureDepthVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); ChumBend(i);
    o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
    return o;
}

half4 CreatureDepthFrag(DepthVaryings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return 0; }
#endif
