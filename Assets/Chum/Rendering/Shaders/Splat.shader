// Blood that has landed: a ragged pool with thrown fingers and a few loose spots, wet at first, brown and matt later.
Shader "Chum/Splat"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Geometry+460" }
        Cull Off ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Splat"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "ChumFx.hlsl"

            QuadOut Vert(QuadIn i)
            {
                QuadOut o = (QuadOut)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 n = normalize(i.b.xyz), t = normalize(cross(abs(n.y) > 0.9 ? float3(0, 0, 1) : float3(0, 1, 0), n)), u = cross(n, t);
                float s, c; sincos(i.a.w, s, c);
                float2 k = float2(i.a.x * c - i.a.y * s, i.a.x * s + i.a.y * c) * i.a.z;
                float3 P = i.positionOS.xyz + t * k.x + u * k.y + n * 0.006;
                float water = P.y < 6 ? ChumWaterHeight(i.positionOS.xz) : 0;
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P);
                o.uv = float4(i.a.xy, i.b.w, i.a.z); o.color = i.color; o.axis = half4(n, 0);
                ChumMedium(P, water, o.through, o.add);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 q = i.uv.xy; float seed = i.uv.z * 0.137, r = length(q), a = atan2(q.y, q.x);
                half2 n = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, q * 0.17 + seed).rb;
                // Fingers: a few directions reach much further than the rest.
                half ray = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, float2(cos(a), sin(a)) * 0.13 + seed * 1.7, 0).a;
                half thin = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, float2(cos(a), sin(a)) * 0.55 + seed, 0).a;
                float reach = 0.34 + 0.20 * n.x + 0.62 * pow(saturate(ray * 0.75 + thin * 0.45 - 0.15), 3);
                half body = saturate((reach - r) * 22);
                float2 g = q * 5.5 + seed * 40, cell = floor(g), f = g - cell - 0.5;
                float h = ChumHash(cell), dot_ = length(f - (float2(ChumHash(cell + 3), ChumHash(cell + 9)) - 0.5) * 0.6);
                half spots = saturate((0.30 * h * h - dot_) * 14) * step(0.45, h) * saturate((0.98 - r) * 6);
                half cover = max(body, spots) * i.color.a;
                clip(cover - 0.01);
                half wet = i.color.r, thick = saturate((reach - r) * 3.2) * (0.6 + 0.4 * n.y);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS.xyz);
                ChumSurface s = (ChumSurface)0;
                // The rim of a pool stands up a little and catches the light.
                half rim = saturate(1 - abs(reach - r - 0.035) * 26) * body;
                half3 N = normalize(i.axis.xyz);
                s.normal = normalize(N + half3(n.x - 0.5, 0, n.y - 0.5) * 0.35 * wet + half3(q.x, 0, q.y) * rim * 0.8 / max(r, 0.1));
                s.albedo = lerp(half3(0.075, 0.018, 0.010), half3(0.30, 0.006, 0.008), wet) * lerp(1.25, 0.55, thick);
                s.smoothness = lerp(0.25, 0.92, wet); s.occlusion = 1;
                half3 c = ChumLight(s, i.positionWS.xyz, V, i.positionWS.w);
                return half4(ChumFinish(c * i.through + i.add), cover * lerp(0.80, 0.97, thick));
            }
            ENDHLSL
        }
    }
}
