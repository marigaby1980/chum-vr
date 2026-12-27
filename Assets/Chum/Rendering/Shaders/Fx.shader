// Spray, foam puffs, dust, smoke, flames, sparks, bubbles, chips: one mesh of quads, one draw call, one blend mode
// (premultiplied, so alpha 0 adds light and alpha 1 covers). The kind of particle travels in TEXCOORD1.w.
Shader "Chum/Fx"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Cull Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "Fx"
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

            // Same order as Presentation/World/FxSim.cs, ParticleLook.
            #define PUFF 0
            #define DROP 1
            #define FLAME 2
            #define SPARK 3
            #define BUBBLE 4
            #define CHIP 5
            #define FLASH 6
            #define SMOKE 7

            QuadOut Vert(QuadIn i)
            {
                QuadOut o = (QuadOut)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                int kind = (int)(i.b.w + 0.5);
                float stretch = kind == DROP ? 0.16 : kind == SPARK ? 0.10 : kind == FLAME ? 0.30 : 0;
                float3 along, P = ChumBillboard(i.positionOS.xyz, i.a.xy, i.a.z, i.b.xyz, stretch, i.a.w, along);
                float water = P.y < 6 ? ChumWaterHeight(i.positionOS.xz) : 0;
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P);
                o.uv = float4(i.a.xy, ChumHash(float2(i.a.w * 3.1, i.b.w + i.a.w)), i.a.z); o.color = i.color; o.axis = half4(along, i.b.w);
                ChumMedium(P, water, o.through, o.add);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                int kind = (int)(i.axis.w + 0.5);
                float2 q = i.uv.xy; float r = length(q), seed = i.uv.z;
                float3 P = i.positionWS.xyz, V = GetWorldSpaceNormalizeViewDir(P);
                half fade = 1;
            #if defined(CHUM_DESKTOP)
                // Melt into whatever stands behind instead of cutting it with a hard line.
                float behind = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)), _ZBufferParams);
                fade = saturate((behind - i.positionCS.w) / max(i.uv.w * 0.7, 0.02));
            #endif
                half3 sun = _MainLightColor.rgb, sky = ChumAmbient(half3(0, 1, 0)) + _ChumFlash.w * half3(0.30, 0.36, 0.50);
                float depth = i.positionWS.w - P.y;
                if (depth > 0) { half3 k = exp(-_ChumWaterFade.rgb * depth); sun *= k; sky *= k; }
                half forward = pow(saturate(dot(-V, _MainLightPosition.xyz)), 5);
                half4 c = 0;
                if (kind == PUFF || kind == SMOKE)
                {
                    half2 n = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, q * 0.22 + seed * 7.3).rb;
                    half2 m = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, q * 0.55 + seed * 3.1).ra;
                    half dense = saturate((1 - r) * 1.6) * saturate(n.x * 1.1 + m.x * 0.7 - 0.45 + (1 - r) * 0.5);
                    half lit = 0.55 + 0.45 * saturate(dot(half3(q.x, q.y, 0.4), half3(0.3, 0.8, 0.2)));
                    half a = saturate(dense * 1.35) * i.color.a * fade;
                    half3 l = sky * 0.9 + sun * (0.30 + 0.35 * lit + (kind == PUFF ? 1.1 : 0.3) * forward);
                    c = half4(i.color.rgb * l * a, a);
                }
                else if (kind == DROP)
                {
                    half a = saturate((1 - r) * 4) * i.color.a;
                    // A clear bead: a bright sky on top, a dark waist, light gathered at the bottom.
                    half3 l = sky * (0.35 + 0.9 * saturate(q.y)) + sun * (0.10 + 1.6 * forward + 1.2 * pow(saturate(1 - length(q - half2(-0.25, 0.35)) * 1.8), 3));
                    c = half4(i.color.rgb * l * a, a * 0.62);
                }
                else if (kind == FLAME)
                {
                    float t = CHUM_TIME;
                    float2 p = float2(q.x, q.y * 0.5 + 0.5);
                    half n = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(p.x * 0.20 + seed * 3, p.y * 0.22 - t * 0.75 - seed)).r;
                    half m = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, float2(p.x * 0.45 - seed, p.y * 0.4 - t * 1.3)).g;
                    float width = lerp(0.95, 0.10, pow(p.y, 0.8)), x = abs(p.x + (n - 0.5) * 1.1 * p.y) / width;
                    half f = saturate((1 - x) * 1.6) * saturate(1.25 - p.y + (m - 0.6)) * saturate(p.y * 9);
                    f = saturate(f * 1.5 - 0.35 * m) * i.color.a;
                    half3 hot = lerp(half3(0.9, 0.09, 0.01), lerp(half3(1.0, 0.36, 0.05), half3(1.0, 0.78, 0.38), saturate(f * 1.7 - 0.7)), saturate(f * 2));
                    c = half4(hot * f * 6.5 * i.color.rgb, f * 0.35) * fade;
                }
                else if (kind == SPARK) { half f = pow(saturate(1 - r), 1.5) * i.color.a; c = half4(i.color.rgb * f * 14, 0); }
                else if (kind == FLASH) { half f = pow(saturate(1 - r), 2.2) * i.color.a; c = half4(i.color.rgb * f * 10 * fade, f * 0.2); }
                else if (kind == BUBBLE)
                {
                    half ring = saturate(1 - abs(r - 0.82) * 7), spot = saturate(1 - length(q - half2(-0.32, 0.38)) * 4.5);
                    half a = saturate((1 - r) * 12) * i.color.a;
                    c = half4((sky * (0.25 + 0.75 * ring * (0.6 + 0.4 * q.y)) + sun * (spot * 2.2 + 0.25 * ring)) * a, a * (0.12 + 0.5 * ring));
                }
                else
                {
                    // Chips and leaves: a small solid sliver.
                    half a = step(abs(q.x) + abs(q.y) * 0.55 * (0.7 + seed), 0.62) * i.color.a;
                    c = half4(i.color.rgb * (sky + sun * (0.35 + 0.65 * seed)) * a, a);
                }
                c.rgb = c.rgb * i.through + i.add * c.a;
                #if defined(CHUM_QUEST)
                c.rgb = ChumFinish(c.rgb);
                #endif
                return c;
            }
            ENDHLSL
        }
    }
}
