// The sea surface: the same sum of waves as Core/Contracts/OceanWaves.cs. Keep the two in step.
#ifndef CHUM_WAVES_INCLUDED
#define CHUM_WAVES_INCLUDED
#include "ChumCore.hlsl"

#define CHUM_WAVES 6
float4 _ChumWaveDir[CHUM_WAVES];     // direction * k (x, z), phase now, height
float4 _ChumWaveShape[CHUM_WAVES];   // direction * sideways push (x, z), k, push

#define CHUM_SWELLS 3
float4 _ChumSwell[CHUM_SWELLS];      // where (x, z), height, 1 / (2 * width * width)
float4 _ChumSwellCount;

/// The hump of water that something big pushes along under the surface: the same as Swell in Core/Contracts/OceanWaves.cs.
float ChumSwell(float2 xz)
{
    float h = 0; int n = (int)_ChumSwellCount.x;
    UNITY_LOOP
    for (int i = 0; i < n; i++) { float2 d = xz - _ChumSwell[i].xy; float q = dot(d, d) * _ChumSwell[i].w; h += _ChumSwell[i].z * (1 - 0.4 * q) * exp(-min(q, 20)); }
    return h;
}
float2 ChumSwellSlope(float2 xz)
{
    float2 g = 0; int n = (int)_ChumSwellCount.x;
    UNITY_LOOP
    for (int i = 0; i < n; i++) { float2 d = xz - _ChumSwell[i].xy; float q = dot(d, d) * _ChumSwell[i].w; g -= d * (2 * _ChumSwell[i].w * _ChumSwell[i].z * (1.4 - 0.4 * q) * exp(-min(q, 20))); }
    return g;
}

float ChumShoreFactor(float depth) { float t = saturate((depth - 0.1) / 6); return 0.12 + 0.88 * t * t * (3 - 2 * t); }

/// Offset of the particle that rests at xz. Waves shorter than a few grid steps are left out instead of aliasing.
float3 ChumWaveOffset(float2 rest, float shore, float spacing)
{
    float3 o = 0;
    for (int i = 0; i < CHUM_WAVES; i++)
    {
        float s, c, keep = saturate((2.6 - spacing * _ChumWaveShape[i].z) / 1.3) * shore;
        sincos(dot(_ChumWaveDir[i].xy, rest) + _ChumWaveDir[i].z, s, c);
        o += float3(_ChumWaveShape[i].x * c, _ChumWaveDir[i].w * s, _ChumWaveShape[i].y * c) * keep;
    }
    return o;
}

/// Upward normal at a rest position; pinch grows from 0 to the steepness where the crests bunch up. lost = slope variance too fine to draw.
float3 ChumWaveNormal(float2 rest, float shore, float footprint, out float pinch, out float lost)
{
    float3 x = float3(1, 0, 0), z = float3(0, 0, 1);
    lost = 0;
    for (int i = 0; i < CHUM_WAVES; i++)
    {
        float s, c, keep = saturate((3.0 - footprint * _ChumWaveShape[i].z) / 2) * shore, h = _ChumWaveDir[i].w;
        float2 k = _ChumWaveDir[i].xy, p = _ChumWaveShape[i].xy;
        sincos(dot(k, rest) + _ChumWaveDir[i].z, s, c);
        x += float3(-p.x * k.x * s, h * k.x * c, -p.y * k.x * s) * keep;
        z += float3(-p.x * k.y * s, h * k.y * c, -p.y * k.y * s) * keep;
        lost += ChumSq(h * _ChumWaveShape[i].z * shore) * 0.5 * (1 - keep / max(shore, 1e-3));
    }
    pinch = 1 - (x.x * z.z - x.z * z.x);
    return normalize(cross(z, x));
}

/// Height of the water over a fixed place, for whatever floats in it, stands in it or lies under it.
float ChumWaterHeight(float2 xz)
{
    float ground = ChumGround(xz).x;
    if (ground > 3) return 0;
    float shore = ChumShoreFactor(-ground);
    float3 o = ChumWaveOffset(xz, shore, 0);
    o = ChumWaveOffset(xz - o.xz, shore, 0);
#if defined(CHUM_DESKTOP)
    o = ChumWaveOffset(xz - o.xz, shore, 0);
#endif
    return o.y + ChumSwell(xz);
}
#endif
