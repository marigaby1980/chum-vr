// Props, items, rafts, structures, rocks and leaves: one set of texture arrays, the layer travels in TEXCOORD1.x.
#ifndef CHUM_PROP_INCLUDED
#define CHUM_PROP_INCLUDED
#include "ChumWaves.hlsl"

TEXTURE2D_ARRAY(_PropA); TEXTURE2D_ARRAY(_PropN); TEXTURE2D_ARRAY(_PropM);

CBUFFER_START(UnityPerMaterial)
    float4 _Tint;
    float4 _Glow;       // added light
    float4 _Surface;    // x wetness, y sway, z blood, w translucency
CBUFFER_END

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    half4 color : COLOR;            // rgb occlusion x tint, a how much wind moves it
    float2 uv : TEXCOORD0;
    float2 layer : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float4 positionWS : TEXCOORD0;  // w = height of the water here
    float3 uv : TEXCOORD1;
    half4 normalWS : TEXCOORD2;     // w = this one's own shade
    half4 tangentWS : TEXCOORD3;
    half4 color : COLOR;
#if defined(CHUM_QUEST)
    half3 through : TEXCOORD4;
    half3 add : TEXCOORD5;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

float3 PropPosition(Attributes i, out float water)
{
    float3 P = TransformObjectToWorld(i.positionOS.xyz), root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
    water = abs(P.y) < 6 || P.y < 0 ? ChumWaterHeight(P.xz) : 0;
    // Models shrunk into a pocket on a board hang still: even a small sway would swing them out of it.
    float sway = i.color.a * _Surface.y * smoothstep(0.5, 1, length(UNITY_MATRIX_M._m00_m10_m20));
    return sway > 0.001 ? ChumSway(P, root, sway, water) : P;
}

Varyings PropVert(Attributes i)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float water;
    float3 P = PropPosition(i, water);
    o.positionWS = float4(P, water);
    o.positionCS = TransformWorldToHClip(P);
    o.uv = float3(i.uv, i.layer.x);
    o.normalWS = half4(TransformObjectToWorldNormal(i.normalOS), ChumHash(floor(float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23) * 7)));
    o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w);
    o.color = i.color;
#if defined(CHUM_QUEST)
    ChumMedium(P, water, o.through, o.add);
#endif
    return o;
}

half4 PropFrag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float layer = floor(i.uv.z + 0.5);
    half4 a = SAMPLE_TEXTURE2D_ARRAY(_PropA, sampler_TrilinearRepeat_Aniso8, i.uv.xy, layer);
    half4 m = SAMPLE_TEXTURE2D_ARRAY(_PropM, sampler_TrilinearRepeat_Aniso8, i.uv.xy, layer);
    half3 t = SAMPLE_TEXTURE2D_ARRAY(_PropN, sampler_TrilinearRepeat_Aniso8, i.uv.xy, layer).rgb * 2 - 1;
    float3 P = i.positionWS.xyz;
    float3 V = GetWorldSpaceNormalizeViewDir(P);

    ChumSurface s = (ChumSurface)0;
    half3 n = normalize(i.normalWS.xyz);
    s.normal = normalize(mul(t, ChumFrame(n, half4(normalize(i.tangentWS.xyz), i.tangentWS.w))));
#if defined(CHUM_LEAF)
    if (!front) { s.normal = -s.normal; n = -n; }
#endif
    half shade = i.normalWS.w;
    s.albedo = a.rgb * i.color.rgb * _Tint.rgb * (0.9 + 0.2 * shade);
    s.metallic = m.r; s.smoothness = m.a;
    s.occlusion = m.g * saturate(0.25 + 0.75 * ChumLum(i.color.rgb));
    // Glow glands are modelled in the bone texture, tinted teal; _Glow.w says how awake they are.
    // Lit inside a lantern it burns with the one flame colour that WorldLook gives every lantern; loose it stays teal.
    half gland = step(abs(layer - 10), 0.5) * saturate((i.color.b - i.color.r) * 1.7), lit = saturate(_Glow.w * 8 - 3.6);
    s.albedo = lerp(s.albedo, half3(0.60, 0.36, 0.16), gland * lit);
    s.emission = _Glow.rgb + a.rgb * lerp(half3(0.16, 1.0, 0.82), half3(0.42, 0.115, 0.015), lit) * (gland * (0.55 + 5.5 * _Glow.w));
    s.translucency = _Surface.w;
#if defined(CHUM_LEAF)
    s.albedo *= lerp(half3(1, 1, 1), half3(1.22, 1.06, 0.62), ChumSq(shade));
    s.smoothness = max(s.smoothness, 0.42);
#endif

    // Soaked up to a hand's width above the waterline, and everywhere in the rain.
    float over = P.y - i.positionWS.w;
    half rain = saturate(_ChumTime.z * 2.5 - 1) * saturate(0.35 + n.y), wet = max(max(saturate(1 - over * 3.2) * step(-1.5, over), rain), _Surface.x);
    half open = (1 - s.metallic) * (1 - s.smoothness * 0.6);
    s.albedo *= 1 - 0.42 * wet * open;
    s.smoothness *= 1 - 0.42 * saturate(n.y) * (1 - s.metallic);     // dry decks are matt: only water makes them shine
    s.smoothness = lerp(s.smoothness, max(s.smoothness, 0.82 - 0.25 * (1 - m.b)), wet);
    half4 patches = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, P.xz * 0.7 + P.y * 0.9);
    // Where the sea keeps slapping it, wood is black and slimy: a ragged band that ends a hand above the water.
    half soaked = smoothstep(0.15, 0.03, over + (patches.r - 0.5) * 0.12) * step(-1.5, over) * open;
    s.albedo *= lerp(1, half3(0.30, 0.34, 0.27), soaked); s.smoothness = max(s.smoothness, 0.86 * soaked);
    // From below, hulls and piles are dark shapes against the bright surface.
    s.occlusion *= lerp(1, saturate(n.y * 0.7 + 0.42), saturate(-over * 6));
    half drops = saturate(_ChumTime.z * 2.5 - 1.25) * saturate(n.y * 1.6 - 0.5) * step(0, over) * saturate(1.3 - distance(P, _WorldSpaceCameraPos) * 0.09);
    if (drops > 0.01) { half3 ring = ChumRainRings(P.xz * 1.3); s.normal = normalize(s.normal + half3(ring.x, 0, ring.y) * (0.5 * drops)); s.albedo = lerp(s.albedo, 0.75, saturate(ring.z * drops * 0.8)); }

    // A low sun rakes over the grain of planks and logs and lights their edges, so that everything on a deck throws its long shadow over it.
    float3 low = _MainLightPosition.xyz; s.normal = normalize(s.normal + half3(low.x, 0, low.z) * (0.16 * saturate(n.y) * saturate(1 - low.y * 2.5)));

    // Blood runs into the low places first.
    half blood = _Surface.z;
    if (blood > 0)
    {
        half spread = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, i.uv.xy * 0.9 + shade).r;
        half k = saturate((blood * 1.5 - spread - 0.35 * m.b) * 4);
        s.albedo = lerp(s.albedo, lerp(half3(0.27, 0.004, 0.006), half3(0.05, 0.002, 0.002), saturate(k * 1.3 - 0.5)), k * 0.94);
        s.smoothness = lerp(s.smoothness, 0.86, k); s.metallic *= 1 - k;
    }

    half3 c = ChumLight(s, P, V, i.positionWS.w);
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

DepthVaryings PropShadowVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float water;
    float3 P = PropPosition(i, water);
    o.positionCS = ChumShadowClip(P, TransformObjectToWorldNormal(i.normalOS));
    return o;
}

DepthVaryings PropDepthVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float water;
    o.positionCS = TransformWorldToHClip(PropPosition(i, water));
    return o;
}

half4 PropDepthFrag(DepthVaryings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return 0; }
#endif
