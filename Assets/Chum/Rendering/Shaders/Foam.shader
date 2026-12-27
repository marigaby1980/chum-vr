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
                half amount = i.a.y * saturate(i.a.x * 6) * saturate((1 - i.a.x) * 1.8);
                half lace = a.r * 0.7 + b.r * 0.4, froth = a.b * 0.5 + b.g * 0.6;
                half cover = max(saturate((lace - (1 - amount) * 0.95) * 3), saturate((froth + amount * 1.5 - 1.35) * 2.4));
                half3 c = 0.86 * (_MainLightColor.rgb * (saturate(_MainLightPosition.y) * 0.8 + 0.15) * ChumShadow(i.positionWS) + ChumAmbient(half3(0, 1, 0)) + _ChumFlash.w * half3(0.30, 0.36, 0.50));
                return half4(ChumFinish(c * i.through + i.add), cover * 0.92);
            }
            ENDHLSL
        }
    }
}
