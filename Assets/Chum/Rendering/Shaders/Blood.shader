// Flying drops. Solid, so they need no sorting: a round bead with a wet highlight, drawn out along its flight.
Shader "Chum/Blood"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off
        AlphaToMask On
        Pass
        {
            Name "Blood"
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
                float3 along, P = ChumBillboard(i.positionOS.xyz, i.a.xy, i.a.z, i.b.xyz, 0.30, 0, along);
                float water = P.y < 6 ? ChumWaterHeight(i.positionOS.xz) : 0;
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P);
                o.uv = float4(i.a.xy, ChumHash(i.positionOS.xz * 31), 0); o.color = i.color; o.axis = half4(along, i.b.w);
                ChumMedium(P, water, o.through, o.add);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // A tear: round head in front, thin tail behind.
                float2 q = i.uv.xy; q.x /= lerp(1, 0.30, saturate(0.5 - q.y * 0.5));
                float r = dot(q, q), edge = fwidth(r) + 1e-4;
                half cover = saturate((1 - r) / edge + 0.5);
                clip(cover - 0.02);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS.xyz);
                half3 up = normalize(i.axis.xyz - V * dot(i.axis.xyz, V) + 1e-4), side = cross(up, V);
                ChumSurface s = (ChumSurface)0;
                s.normal = normalize(side * q.x + up * q.y * 0.8 + V * sqrt(max(1 - r, 0.05)));
                s.albedo = lerp(half3(0.42, 0.007, 0.010), half3(0.10, 0.003, 0.004), i.color.a);
                s.smoothness = 0.9; s.occlusion = 1; s.translucency = 0.35;
                half3 c = ChumLight(s, i.positionWS.xyz, V, i.positionWS.w) + ChumRaw(s.albedo, s.normal, i.positionWS.w - i.positionWS.y);
                return half4(ChumFinish(c * i.through + i.add), cover);
            }
            ENDHLSL
        }
    }
}
