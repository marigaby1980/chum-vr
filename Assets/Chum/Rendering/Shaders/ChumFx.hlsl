// Shared by everything that is drawn as quads built in Presentation/World/Quads.cs.
#ifndef CHUM_FX_INCLUDED
#define CHUM_FX_INCLUDED
#include "ChumWaves.hlsl"
TEXTURE2D(_ChumFoam);

struct QuadIn
{
    float4 positionOS : POSITION;   // centre, world space
    half4 color : COLOR;
    float4 a : TEXCOORD0;           // corner (-1..1), size, spin or stretch
    float4 b : TEXCOORD1;           // velocity or normal, kind or age
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct QuadOut
{
    float4 positionCS : SV_POSITION;
    float4 positionWS : TEXCOORD0;  // w = height of the water here
    float4 uv : TEXCOORD1;          // corner, two spare
    half4 color : COLOR;
    half4 axis : TEXCOORD2;         // long axis in the world, kind
    half3 through : TEXCOORD3;
    half3 add : TEXCOORD4;
    UNITY_VERTEX_OUTPUT_STEREO
};

/// A quad facing the eye, pulled out along its motion. Returns its long axis.
float3 ChumBillboard(float3 centre, float2 corner, float size, float3 velocity, float stretch, float spin, out float3 along)
{
    float3 v = normalize(_WorldSpaceCameraPos - centre), side, up;
    float speed = length(velocity);
    if (stretch > 0 && speed > 0.01)
    {
        up = velocity / speed;
        side = cross(up, v); side = dot(side, side) < 1e-4 ? float3(1, 0, 0) : normalize(side);
        along = up; up *= size * (1 + min(speed * stretch, 9));
    }
    else
    {
        side = normalize(cross(abs(v.y) > 0.98 ? float3(0, 0, 1) : float3(0, 1, 0), v)); up = cross(v, side);
        float s, c; sincos(spin, s, c);
        float3 t = side * c + up * s; up = up * c - side * s; side = t; along = up; up *= size;
    }
    return centre + side * (corner.x * size) + up * corner.y;
}
#endif
