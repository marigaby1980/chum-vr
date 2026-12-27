// The island and the sea floor. Six texture sets; every pixel uses the two or three that matter most there.
#ifndef CHUM_TERRAIN_INCLUDED
#define CHUM_TERRAIN_INCLUDED
#include "ChumWaves.hlsl"

TEXTURE2D_ARRAY(_TerrainA); TEXTURE2D_ARRAY(_TerrainN); TEXTURE2D_ARRAY(_TerrainM);
TEXTURE2D(_ChumGrains);          // red brightness, green and blue slope, alpha the shade between grains

CBUFFER_START(UnityPerMaterial)
    float4 _Grass;
CBUFFER_END

#define SAND 0
#define WET 1
#define GRASS 2
#define SOIL 3
#define CLIFF 4
#define REEF 5

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    half4 color : COLOR;            // grass, jungle soil, rock, reef; the rest is sand
    float4 uv : TEXCOORD0;          // obsidian, damp, occlusion
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float4 positionWS : TEXCOORD0;  // w = height of the water here
    half4 normalWS : TEXCOORD1;     // w = obsidian
    half4 kinds : TEXCOORD2;
    half2 misc : TEXCOORD3;
#if defined(CHUM_QUEST)
    half3 through : TEXCOORD4;
    half3 add : TEXCOORD5;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings TerrainVert(Attributes i)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 P = TransformObjectToWorld(i.positionOS.xyz);
    float water = P.y < 2 ? ChumWaterHeight(P.xz) : 0;
    o.positionWS = float4(P, water);
    o.positionCS = TransformWorldToHClip(P);
    o.normalWS = half4(TransformObjectToWorldNormal(i.normalOS), i.uv.x);
    o.kinds = i.color; o.misc = i.uv.yz;
#if defined(CHUM_QUEST)
    ChumMedium(P, water, o.through, o.add);
#endif
    return o;
}

struct Pick { float weight; float layer; float2 uv; float2 dx, dy; float3 axis; };

void Consider(inout Pick a, inout Pick b, inout Pick c, float w, float layer, float2 uv, float3 axis)
{
    Pick p; p.weight = w; p.layer = layer; p.uv = uv; p.dx = ddx(uv); p.dy = ddy(uv); p.axis = axis;
    if (w > a.weight) { c = b; b = a; a = p; }
    else if (w > b.weight) { c = b; b = p; }
    else if (w > c.weight) c = p;
}

struct Layer { half3 albedo; half3 slope; half4 mask; half weight; };

Layer Fetch(Pick p, half far)
{
    Layer l = (Layer)0;
    if (p.weight <= 0.004) return l;
    l.albedo = SAMPLE_TEXTURE2D_ARRAY_GRAD(_TerrainA, sampler_TrilinearRepeat_Aniso8, p.uv, p.layer, p.dx, p.dy).rgb;
    l.mask = SAMPLE_TEXTURE2D_ARRAY_GRAD(_TerrainM, sampler_TrilinearRepeat_Aniso8, p.uv, p.layer, p.dx, p.dy);
    half3 t = SAMPLE_TEXTURE2D_ARRAY_GRAD(_TerrainN, sampler_TrilinearRepeat_Aniso8, p.uv, p.layer, p.dx, p.dy).rgb * 2 - 1;
#if defined(CHUM_DESKTOP)
    // The same pattern again, five times larger, takes over in the distance: no visible tiling from the peak.
    if (far > 0.01)
    {
        half3 big = SAMPLE_TEXTURE2D_ARRAY_GRAD(_TerrainA, sampler_TrilinearRepeat_Aniso8, p.uv.yx * 0.19 + 0.37, p.layer, p.dx.yx * 0.19, p.dy.yx * 0.19).rgb;
        l.albedo = lerp(l.albedo, sqrt(l.albedo * big), far);
    }
#endif
    // Slopes add up in world space whichever way the texture was projected.
    l.slope = p.axis.y > 0.5 ? half3(t.x, 0, t.y) : p.axis.x > 0.5 ? half3(0, t.y, t.x) : half3(t.x, t.y, 0);
    l.weight = p.weight;
    return l;
}

half4 TerrainFrag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 P = i.positionWS.xyz;
    float water = i.positionWS.w, over = P.y - water, dist = distance(P, _WorldSpaceCameraPos);
    float3 V = GetWorldSpaceNormalizeViewDir(P);
    half3 n = normalize(i.normalWS.xyz);
    half4 wide = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, P.xz * 0.021);
    half4 fine = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, P.xz * 0.13 + 0.3);

    // Sand is dark and firm up to where the last waves ran, rippled where the tide goes over it.
    // Far off the wet edge would be thinner than a pixel and an islet would float: there it reaches higher, with a broken line of surf below it.
    float away = saturate(dist / 60 - 1) * dist;
    half tide = 0.16 + 0.20 * wide.r + 0.07 * fine.g + min(away * 0.0050, 1.3), damp = saturate((tide - over) * 7);
    half sand = saturate(1 - dot(i.kinds, 1)), ribs = max(smoothstep(0.02, 0.98, i.misc.x * 1.15 - (fine.r - 0.4) * 0.35), saturate((-over - 0.15) * 1.4) * (0.35 + 0.65 * wide.g));
    float3 q = P;
    Pick a = (Pick)0, b = (Pick)0, c = (Pick)0;
    const float3 Y = float3(0, 1, 0);
    // Dry sand is laid twice, the second time turned, shifted and larger, and noise picks the one to read: no ripple comes back at regular steps.
    half dry = sand * (1 - ribs), other = smoothstep(0.42, 0.58, fine.g) * saturate(1 - ribs * 5);
    Consider(a, b, c, dry * (1 - other), SAND, q.xz / 2.1, Y);
    Consider(a, b, c, dry * other, SAND, float2(dot(q.xz, float2(0.966, 0.259)), dot(q.xz, float2(-0.259, 0.966))) / 2.5 + 0.37, Y);
    Consider(a, b, c, sand * ribs, WET, q.xz / 2.6, Y);
    // Grass hangs over the lip of a bank and creeps down it in tongues, so no bank ends in a ruled line.
    half creep = i.kinds.y * smoothstep(0.44, 0.60, 0.55 * fine.r + 0.30 * wide.g + 0.42 * i.kinds.x);
    Consider(a, b, c, i.kinds.x + creep, GRASS, q.xz / 2.3, Y);
    Consider(a, b, c, i.kinds.y - creep, SOIL, q.xz / 2.4, Y);
    Consider(a, b, c, i.kinds.w, REEF, q.xz / 3.7, Y);
    half3 side = pow(abs(n), 5); side /= dot(side, 1);
    Consider(a, b, c, i.kinds.z * side.y, CLIFF, q.xz / 4.6, Y);
    Consider(a, b, c, i.kinds.z * side.x, CLIFF, q.zy / 4.6, float3(1, 0, 0));
    Consider(a, b, c, i.kinds.z * side.z, CLIFF, q.xy / 4.6, float3(0, 0, 1));

    float2 grainX = ddx(P.xz) * 3.3, grainY = ddy(P.xz) * 3.3;
    half far = saturate(dist / 45 - 0.25) * 0.75;
    Layer x = Fetch(a, far), y = Fetch(b, far);
#if defined(CHUM_DESKTOP)
    Layer z = Fetch(c, far);
#else
    Layer z = (Layer)0;
#endif
    // Whichever stands higher wins, so grass grows out of cracks instead of fading over them.
    half3 h = half3(x.weight * (0.35 + x.mask.b), y.weight * (0.35 + y.mask.b), z.weight * (0.35 + z.mask.b));
    half top = max(h.x, max(h.y, h.z)) - lerp(0.16, 0.62, sand);           // dry and wet sand are one stuff: they melt into each other
    h = max(h - top, 0); h /= max(dot(h, 1), 1e-4);

    ChumSurface s = (ChumSurface)0;
    half4 mask = x.mask * h.x + y.mask * h.y + z.mask * h.z;
    s.albedo = x.albedo * h.x + y.albedo * h.y + z.albedo * h.z;
    half3 slope = x.slope * h.x + y.slope * h.y + z.slope * h.z;
    half close = saturate(1.35 - dist / 70);
    s.normal = normalize(n + slope * lerp(0.35, 1.0, close) * (1 - 0.42 * sand * ribs) * lerp(1, 0.45 + 0.85 * smoothstep(0.3, 0.7, 0.5 * (wide.g + fine.r)), dry));     // rows come and go
    s.occlusion = lerp(1, mask.g, close) * i.misc.y;
    s.smoothness = mask.a * 0.9; s.metallic = 0;

    // Hands walk on this: single grains within reach, finer than any ground texture can hold.
    half reach = saturate(1.25 - dist / 5) * sand * (1 - 0.7 * max(damp, ribs));
    if (reach > 0.004)
    {
        half4 g = SAMPLE_TEXTURE2D_GRAD(_ChumGrains, sampler_TrilinearRepeat_Aniso8, P.xz * 3.3, grainX, grainY);
    #if defined(CHUM_DESKTOP)
        g = lerp(g, SAMPLE_TEXTURE2D_GRAD(_ChumGrains, sampler_TrilinearRepeat_Aniso8, P.zx * 2.1 + 0.37, grainX.yx * 0.636, grainY.yx * 0.636).rbga, 0.4);
    #endif
        s.albedo *= 1 + (g.r - 0.5) * (1.35 * reach);
        s.normal = normalize(s.normal + half3(g.g - 0.5, 0, g.b - 0.5) * (0.85 * reach));
        s.occlusion *= 1 - 0.5 * reach * (1 - g.a);
    }

    // Large, slow changes of colour: dry and lush grass, pale and golden sand.
    half green = i.kinds.x + creep;
    s.albedo *= 0.89 + 0.20 * lerp(wide.g, fine.r, 0.35);
    s.albedo *= lerp(1, half3(0.93, 0.87, 0.82), sand - dry);
    s.albedo = lerp(s.albedo, s.albedo * lerp(half3(1.28, 1.05, 0.62), half3(0.72, 0.95, 0.80), wide.r) * _Grass.rgb, green);
    // Obsidian: black glass with a violet sheen.
    half glass = saturate(i.normalWS.w * 1.4 - mask.b * 0.4);
    s.albedo = lerp(s.albedo, s.albedo * half3(0.16, 0.14, 0.21), glass);
    s.smoothness = lerp(s.smoothness, 0.72 + 0.2 * fine.g, glass * 0.8);

    half stone = saturate(i.kinds.z + i.kinds.w), rain = saturate(_ChumTime.z * 2.5 - 1) * 0.8;
    half soak = max(max(damp, i.misc.x * 0.5) * lerp(1, 0.75, stone), rain);
    s.albedo *= lerp(1, half3(0.52, 0.49, 0.47), soak * (1 - 0.35 * stone));
    // A mirror-thin film where the water has only just drained away.
    half film = saturate((0.085 + 0.05 * wide.r - over) * 16) * (1 - stone * 0.5);
    s.smoothness = max(s.smoothness, max(0.56 * soak, max(0.90 * film, 0.62 * rain * saturate(n.y))));
    s.normal = normalize(lerp(s.normal, n, film * 0.8));

    half surf = saturate(1.6 - over / max(min(away * 0.0024, 0.6), 1e-3)) * smoothstep(0.36, 0.52, wide.g) * saturate(away * 0.02) * step(-0.3, over);
    s.albedo = lerp(s.albedo, 0.85, surf); s.smoothness *= 1 - surf; s.translucency = 0.7 * surf;     // spray lights up against a low sun

    half3 col = ChumLight(s, P, V, water);
#if defined(CHUM_QUEST)
    col = col * i.through + i.add;
#else
    half3 through, add;
    ChumMedium(P, water, through, add);
    col = col * through + add;
#endif
    return half4(ChumFinish(col), 1);
}

struct DepthVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthVaryings TerrainShadowVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = ChumShadowClip(TransformObjectToWorld(i.positionOS.xyz), TransformObjectToWorldNormal(i.normalOS));
    return o;
}

DepthVaryings TerrainDepthVert(Attributes i)
{
    DepthVaryings o = (DepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
    return o;
}

half4 TerrainDepthFrag(DepthVaryings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return 0; }
#endif
