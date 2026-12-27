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

/// 0 outside every wound, 1 in the middle of one. fresh: 1 just now, 0 minutes ago.
half WoundAt(float3 p, half ragged, out half fresh, out half lip, out half around)
{
    float4 w[8] = { _Wound0, _Wound1, _Wound2, _Wound3, _Wound4, _Wound5, _Wound6, _Wound7 };
    float age[8] = { _WoundAge0.x, _WoundAge0.y, _WoundAge0.z, _WoundAge0.w, _WoundAge1.x, _WoundAge1.y, _WoundAge1.z, _WoundAge1.w };
    half deep = 0; fresh = 0; lip = 0; around = 0;
    int n = (int)_Look2.w;
    for (int i = 0; i < n; i++)
    {
        float d = length(p - w[i].xyz) / max(w[i].w, 1e-3) + (ragged - 0.5) * 0.55;
        half k = saturate((1 - d) * 3.2);
        lip = max(lip, saturate(1 - abs(d - 1.02) * 9));
        if (k > deep) { deep = k; fresh = exp(-age[i] / 45); }
        fresh = max(fresh, saturate(1.6 - d) * 0.6 * exp(-age[i] / 45));
        around = max(around, saturate((1.8 - d) * 0.9) * exp(-age[i] / 120));
    }
    return deep;
}

half4 CreatureFrag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    half4 a = SAMPLE_TEXTURE2D(_AlbedoTex, sampler_TrilinearRepeat_Aniso8, i.uv);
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

    // ---- torn open: raw flesh with a pale lip, darkening as it dries
    half fresh, lip, around, deep = WoundAt(i.bind, noise.r * 0.65 + noise.b * 0.35, fresh, lip, around);
    // A flayed carcass loses its hide in sheets, not evenly: big ragged patches that grow with every cut.
    half sheet = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.bind.z, i.bind.x + i.bind.y) * 0.55).r;
    half strip = smoothstep(0, 0.13, _Look2.y * 1.55 - 0.16 - sheet * 0.95 - noise.b * 0.20);
    half raw = max(deep, strip);
    if (raw > 0.001 || lip > 0.001)
    {
        float2 fuv = float2(i.bind.z, i.bind.x + i.bind.y) * 1.4;         // in metres on the body: its uvs are stretched along the flanks
        half3 meat = SAMPLE_TEXTURE2D_ARRAY(_PropA, sampler_TrilinearRepeat_Aniso8, fuv, FLESH).rgb;
        half3 mt = SAMPLE_TEXTURE2D_ARRAY(_PropN, sampler_TrilinearRepeat_Aniso8, fuv, FLESH).rgb * 2 - 1;
        meat = lerp(meat * half3(0.42, 0.24, 0.24), meat * half3(0.72, 0.52, 0.52), max(fresh, strip * 0.6)) * lerp(1.25, 0.45, deep * deep);
        // Under the hide lies a pale layer of fat, then meat, then the ribs.
        half fat = saturate(strip * (1 - strip) * 5 + 0.5 * strip * smoothstep(0.52, 0.70, noise.g));
        meat = lerp(meat, half3(0.62, 0.40, 0.29) * (0.75 + 0.5 * noise.a), saturate(fat));
        half bone = saturate((_Look2.y - 0.62) * 3) * saturate(noise.b * 2 - 0.5);
        meat = lerp(meat, half3(0.72, 0.62, 0.46) * (0.7 + 0.3 * noise.g), bone);
        s.albedo = lerp(s.albedo * lerp(1, half3(0.8, 0.34, 0.30), lip * 0.8), meat, saturate(raw * 1.4));
        s.smoothness = lerp(s.smoothness, 0.36 + 0.30 * max(fresh, look.z) * noise.r, raw);
        t = normalize(lerp(t, mt * half3(1.6, 1.6, 1), raw)); s.metallic *= 1 - raw; hair *= 1 - raw;
        s.occlusion *= lerp(1, 0.62, deep); s.translucency = max(s.translucency, 0.18 * raw);
    }
    s.normal = normalize(mul(t, ChumFrame(n, half4(normalize(i.tangentWS.xyz), i.tangentWS.w))));

    // ---- blood and water on top
    float over = P.y - i.positionWS.w;
    half wet = max(look.z, max(saturate(1 - over * 2.5), saturate(_ChumTime.z * 2.5 - 1) * 0.7));
    half blood = look.w * lerp(0.6, 1, saturate(fur.w)) + 0.55 * around;     // hide sheds it, fur soaks it up
    // It runs: long streaks down the flanks, so that hide always shows between them.
    half run = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.bind.z * 1.3, i.bind.y * 0.30 + i.bind.x * 0.2)).r;
    half k = saturate((blood * 1.05 - run * 0.95 - noise.a * 0.30 + 0.04) * 4) * saturate(blood * 4) * (over < -0.3 ? 0.35 : 1);
    half3 gore = lerp(half3(0.33, 0.006, 0.008), half3(0.085, 0.003, 0.004), saturate(k * 1.2 - 0.35 + noise.g * 0.4));
    s.albedo *= 1 - wet * lerp(0.12, 0.45, hair);
    s.albedo = lerp(s.albedo, gore, k * 0.92);
    s.smoothness = lerp(lerp(s.smoothness, max(s.smoothness, lerp(0.56 + 0.20 * noise.r, 0.52, hair)), wet), 0.52 + 0.30 * noise.r, k);
    s.metallic *= 1 - k;

    half4 e = SAMPLE_TEXTURE2D(_GlowTex, sampler_TrilinearRepeat_Aniso8, i.uv);
    // Glow map alpha: 1 = eye, 0 = gland (lure, gill sacs).
    s.emission = e.rgb * _GlowTint.rgb * lerp(look.y * 5.5, look.x * 3.0, e.a) + half3(0.9, 0.10, 0.06) * (_Look2.x * (0.15 + 0.5 * pow(1 - saturate(dot(s.normal, V)), 2)));

    half3 c = ChumLight(s, P, V, i.positionWS.w);
    // Fur catches the light at its edge; so does wet hide.
    half rim = pow(1 - saturate(dot(n, V)), 3.2);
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
