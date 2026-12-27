// Guts: wet, lumpy, pink-grey tubes with dark veins and a hard highlight.
Shader "Chum/Guts"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Guts"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "ChumWaves.hlsl"
            struct In { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 positionCS : SV_POSITION; float4 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float4 uv : TEXCOORD2; half3 through : TEXCOORD3; half3 add : TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };
            Out Vert(In i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 P = TransformObjectToWorld(i.positionOS.xyz);
                float water = P.y < 6 ? ChumWaterHeight(P.xz) : 0;
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P); o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.uv = i.uv;
                ChumMedium(P, water, o.through, o.add);
                return o;
            }
            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 q = float2(i.uv.x * 0.35, i.uv.y * 0.9);
                half4 n = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, q * 2.1), m = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, q * float2(6, 5));
                half vein = saturate(1 - abs(n.r - 0.5) * 16), blood = saturate((n.g - 0.46) * 5), dark = saturate((SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, q * 0.9 + 0.37).r - 0.52) * 6);
                ChumSurface s = (ChumSurface)0;
                s.albedo = lerp(half3(0.62, 0.27, 0.23), half3(0.46, 0.13, 0.12), m.b);
                s.albedo = lerp(s.albedo, half3(0.20, 0.03, 0.06), max(vein * 0.6, dark * 0.75));
                s.albedo = lerp(s.albedo, half3(0.26, 0.006, 0.008), blood * 0.85);
                // uv.w = 1: not gut but a strand of flesh, with pale threads along it.
                half threads = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.uv.x * 0.55, i.uv.y * 0.35)).r;
                s.albedo = lerp(s.albedo, lerp(half3(0.34, 0.012, 0.012), half3(0.62, 0.24, 0.18), saturate(threads * 3 - 1.5)), i.uv.w);
                s.normal = normalize(normalize(i.normalWS) + (half3(n.r, m.r, n.g) - 0.5) * 0.55);
                s.smoothness = 0.80 + 0.12 * blood; s.occlusion = 0.75 + 0.25 * m.g; s.translucency = 0.45;
                half3 c = ChumLight(s, i.positionWS.xyz, GetWorldSpaceNormalizeViewDir(i.positionWS.xyz), i.positionWS.w) + ChumRaw(s.albedo, s.normal, i.positionWS.w - i.positionWS.y);
                return half4(ChumFinish(c * i.through + i.add), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Shadow"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "ChumCore.hlsl"
            struct In { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Out Vert(In i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = ChumShadowClip(TransformObjectToWorld(i.positionOS.xyz), TransformObjectToWorldNormal(i.normalOS));
                return o;
            }
            half4 Frag(Out i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return 0; }
            ENDHLSL
        }
    }
}
