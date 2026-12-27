// Falling rain, wrapped round the eye like the motes. The number of drops drawn follows the storm.
Shader "Chum/Rain"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+20" }
        Cull Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "Rain"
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
                const float3 box = float3(16, 11, 16);
                float3 seed = i.positionOS.xyz, fall = float3(_ChumWind.x * _ChumWind.z * 0.55, -10.5 - 2 * seed.x, _ChumWind.y * _ChumWind.z * 0.55);
                float3 P = (frac(seed + (fall * CHUM_TIME - _WorldSpaceCameraPos) / box) - 0.5) * box + _WorldSpaceCameraPos;
                float far = distance(P, _WorldSpaceCameraPos);
                half amount = saturate(_ChumTime.z * 2 - 0.8), show = step(i.color.a, amount) * saturate((7.8 - far) * 0.8) * saturate(far - 0.35) * step(_ChumEye.x, P.y);
                float3 up = normalize(-fall), side = normalize(cross(up, _WorldSpaceCameraPos - P));
                P += (side * i.a.x * (0.0016 + 0.0005 * far) + up * i.a.y * 0.24) * step(0.001, show);
                o.positionCS = TransformWorldToHClip(P); o.positionWS = float4(P, 0); o.uv = float4(i.a.xy, 0, 0);
                half3 light = ChumAmbient(half3(0, 1, 0)) * 1.3 + _ChumFlash.w * half3(0.42, 0.50, 0.66);
                for (int k = 0; k < (int)_ChumLightCount.x; k++) { float3 q = _ChumLightPos[k].xyz - P; float d2 = dot(q, q); light += _ChumLightColor[k].rgb * saturate(1 - d2 * _ChumLightPos[k].w) / (d2 + 0.4) * 1.6; }
                o.color = half4(light, 0.24 * show);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half a = (1 - i.uv.x * i.uv.x) * (1 - i.uv.y * i.uv.y) * i.color.a;
                return half4(ChumFinish(i.color.rgb) * a, a * 0.55);
            }
            ENDHLSL
        }
    }
}
