// Beams of sunlight under water: tall quads that stand in fixed places in the sea, hang from the surface along the bent
// light, and flicker with the waves above. Purely additive.
Shader "Chum/Shafts"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+5" }
        Cull Off ZWrite Off
        Blend One One
        Pass
        {
            Name "Shafts"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #include "ChumFx.hlsl"
            #if defined(CHUM_DESKTOP)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif

            QuadOut Vert(QuadIn i)
            {
                QuadOut o = (QuadOut)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                const float box = 34;
                float3 seed = i.positionOS.xyz;
                float2 at = (frac(seed.xz - _WorldSpaceCameraPos.xz / box) - 0.5) * box + _WorldSpaceCameraPos.xz;
                float2 lean = _MainLightPosition.xz * 0.752;
                float3 down = -normalize(float3(lean.x, sqrt(1 - dot(lean, lean)), lean.y));
                float length_ = lerp(9, 19, seed.y), top = _ChumEye.x + 0.1;
                float3 P = float3(at.x, top, at.y) + down * (length_ * (0.5 - 0.5 * i.a.y));
                float3 side = normalize(cross(down, _WorldSpaceCameraPos - P));
                P += side * (i.a.x * i.a.z * (0.8 + 0.7 * (0.5 - 0.5 * i.a.y)));
                float far = distance(at, _WorldSpaceCameraPos.xz);
                half show = saturate((box * 0.5 - far) * 0.25) * saturate(far * 0.35 - 0.5) * _ChumEye.z * saturate(_MainLightPosition.y * 5);
                // The same beam brightens and dies as wave crests pass over it.
                float t = CHUM_TIME;
                half beat = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(t * (0.5 + seed.y * 0.5) + seed.x * 40), 2);
                o.positionWS = float4(P, top); o.positionCS = TransformWorldToHClip(P);
                o.uv = float4(i.a.xy, seed.x * 17, 0.5 - 0.5 * i.a.y);
                half3 add; ChumMedium(P, top, o.through, add);
                half towards = 0.35 + 1.5 * pow(saturate(dot(normalize(P - _WorldSpaceCameraPos), -down)), 2);
                o.color = half4(_MainLightColor.rgb * exp(-_ChumWaterFade.rgb * max(top - P.y, 0)) * o.through * (show * beat * towards), 1);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half n = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(i.uv.x * 0.10 + i.uv.z, i.uv.y * 0.02 + CHUM_TIME * 0.013)).a;
                half edge = saturate(1 - i.uv.x * i.uv.x), ends = saturate(i.uv.w * 12) * pow(saturate(1 - i.uv.w), 1.3);
                half soft = 1;
            #if defined(CHUM_DESKTOP)
                soft = saturate((LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)), _ZBufferParams) - i.positionCS.w) * 0.7);
            #endif
                return half4(i.color.rgb * (edge * edge * (0.25 + n) * ends * soft * 0.085), 0);
            }
            ENDHLSL
        }
    }
}
