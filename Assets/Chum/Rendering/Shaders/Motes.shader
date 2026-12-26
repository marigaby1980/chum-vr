// Specks drifting down through the water. The mesh never changes: the vertex shader keeps wrapping it round the eye.
Shader "Chum/Motes"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }
        Cull Off ZWrite Off
        Blend One One
        Pass
        {
            Name "Motes"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #include "ChumFx.hlsl"

            QuadOut Vert(QuadIn i)
            {
                QuadOut o = (QuadOut)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                const float box = 9;
                float t = CHUM_TIME; float3 seed = i.positionOS.xyz;
                float3 drift = float3(sin(t * 0.21 + seed.y * 9) * 0.25, -t * (0.05 + 0.05 * seed.x), cos(t * 0.17 + seed.z * 9) * 0.25);
                float3 P = (frac(seed + (drift - _WorldSpaceCameraPos) / box) - 0.5) * box + _WorldSpaceCameraPos;
                float far = distance(P, _WorldSpaceCameraPos), water = _ChumEye.x;
                half show = saturate((water - P.y) * 4) * saturate((box * 0.5 - far) * 0.6) * saturate(far * 2.5 - 0.4);
                float3 along;
                P = ChumBillboard(P, i.a.xy, i.a.z * (show > 0 ? 1 : 0), 0, 0, seed.x * 6 + t * 0.2, along);
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P); o.uv = float4(i.a.xy, 0, 0);
                float depth = max(water - P.y, 0);
                half3 light = (ChumAmbient(half3(0, 1, 0)) + _MainLightColor.rgb * (0.35 + 1.6 * pow(saturate(dot(normalize(P - _WorldSpaceCameraPos), _MainLightPosition.xyz)), 3))) * exp(-_ChumWaterFade.rgb * depth);
                for (int k = 0; k < (int)_ChumLightCount.x; k++) { float3 q = _ChumLightPos[k].xyz - P; light += _ChumLightColor[k].rgb * saturate(1 - dot(q, q) * _ChumLightPos[k].w) / (dot(q, q) + 0.3); }
                ChumMedium(P, water, o.through, o.add);
                o.color = half4(light * o.through * show * i.color.a, 1);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half a = saturate(1 - dot(i.uv.xy, i.uv.xy));
                return half4(i.color.rgb * a * a * 0.55, 0);
            }
            ENDHLSL
        }
    }
}
