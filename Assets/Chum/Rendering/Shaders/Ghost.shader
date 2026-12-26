// What you are about to build: a see-through shape with a bright rim. Teal when it fits, coral when it does not.
Shader "Chum/Ghost"
{
    Properties { _Tint ("Colour, strength", Vector) = (0.036, 0.63, 0.49, 0.55) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Cull Back ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #include "ChumCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
            CBUFFER_END
            struct In { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Out Vert(In i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half rim = pow(1 - saturate(dot(normalize(i.normalWS), half3(GetWorldSpaceNormalizeViewDir(i.positionWS)))), 2);
                half band = 0.5 + 0.5 * sin((i.positionWS.y * 26 - CHUM_TIME * 3.5));
                half3 c = _Tint.rgb * (0.7 + 2.2 * rim + 0.35 * band * band);
                return half4(ChumFinish(c), saturate(_Tint.a * (0.45 + 0.8 * rim + 0.15 * band)));
            }
            ENDHLSL
        }
    }
}
