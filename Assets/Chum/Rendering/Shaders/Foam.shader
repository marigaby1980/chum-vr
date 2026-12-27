// White water that something made: the seam round a raft, wakes, rings. A flat mesh that rides the same waves as the sea.
Shader "Chum/Foam"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-300" }
        Cull Off ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Foam"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "ChumFx.hlsl"

            struct In { float4 positionOS : POSITION; float4 a : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };  // across 0..1, amount
            struct Out { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 a : TEXCOORD1; half3 through : TEXCOORD2; half3 add : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            Out Vert(In i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 P = i.positionOS.xyz;
                P.y = ChumWaterHeight(P.xz) + 0.012;
                o.positionWS = P; o.positionCS = TransformWorldToHClip(P); o.a = i.a;
                ChumMedium(P, P.y - 1e-3, o.through, o.add);
                return o;
            }

            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 xz = i.positionWS.xz;
                float t = CHUM_TIME;
                half3 a = SAMPLE_TEXTURE2D(_ChumFoam, sampler_TrilinearRepeat_Aniso8, xz * 0.42 + t * 0.012).rgb, b = SAMPLE_TEXTURE2D(_ChumFoam, sampler_TrilinearRepeat_Aniso8, float2(xz.y, -xz.x) * 0.95 - t * 0.017).rgb;
                half blood = i.a.z, amount = i.a.y * saturate(i.a.x * 6 + blood) * saturate((1 - i.a.x) * 1.8);
                half lace = a.r * 0.7 + b.r * 0.4, froth = a.b * 0.5 + b.g * 0.6;
                half3 day = ChumAmbient(half3(0, 1, 0)) + _ChumFlash.w * half3(0.30, 0.36, 0.50), sun = _MainLightColor.rgb * (saturate(_MainLightPosition.y) * 0.8 + 0.15) * ChumShadow(i.positionWS);
                // Thin foam is a net of threads; thick foam fills its holes with bubbles but never closes into a sheet.
                half cover = max(saturate((lace - (1 - amount) * 0.95) * 2.6), saturate((froth + amount * 1.25 - 1.30) * 1.9)) * (0.72 + 0.28 * b.b);
                // Along a hull the sea slaps: foam is thrown up in places, spreads and tears open, and in between the wet log stands in dark water.
                half4 beat = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, xz * 0.21 + float2(0.021, -0.016) * t);
                half lap = i.a.y * saturate(i.a.x * 9 - 0.3) * (1.12 - i.a.x * i.a.x * 0.9) + (beat.r - 0.49) * 1.16;
                half thread = saturate((lace - 0.41) * 2.05) * 0.8 + saturate(froth) * 0.25;
                half seam = smoothstep(1 - lap, 1.42 - lap, thread) * saturate(i.a.x * 14 - 0.4) * saturate((1 - i.a.x) * 5);
                cover = lerp(cover, seam * (0.66 + 0.30 * b.b), i.a.w);
                // Blood on the water: a film that is thick against the body and drifts off in tongues.
                half4 w = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, xz * 0.16 + t * 0.004), z = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, xz * 0.55 + (w.rg - 0.5) * 0.35);
                half film = saturate(i.a.y * 1.25 - i.a.x * 1.15 + (w.r * 0.7 + z.g * 0.5 - 0.55) * 1.1); film = film * film * (3 - 2 * film);
                half3 c = lerp(0.86 * (sun + day), lerp(half3(0.050, 0.013, 0.008), half3(0.120, 0.005, 0.004), film) * (sun * 0.8 + day) + day * 0.018, blood);
                return half4(ChumFinish(c * i.through + i.add), lerp(cover * 0.92, film * 0.86, blood));
            }
            ENDHLSL
        }
    }
}
