// Blood under water: ribbons that a wound pours out, and small billows where they begin. Premultiplied. The kind travels in TEXCOORD1.w
// (Presentation/World/FxSim.cs, ParticleLook).
Shader "Chum/Ink"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Cull Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "Ink"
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

            #define INK 8
            #define RIBBON 9

            QuadOut Vert(QuadIn i)
            {
                QuadOut o = (QuadOut)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                int kind = (int)(i.b.w + 0.5);
                float3 along, P; float seed = ChumHash(float2(i.a.w * 3.1, i.b.w + i.a.w));
                if (kind == RIBBON)
                {
                    float3 side = cross(i.b.xyz, normalize(_WorldSpaceCameraPos - i.positionOS.xyz)); float l = length(side);
                    P = i.positionOS.xyz + side * (i.a.x * i.a.z / max(l, 0.15)); along = i.b.xyz; seed = i.a.w;
                }
                else P = ChumBillboard(i.positionOS.xyz, i.a.xy, i.a.z, i.b.xyz, 0, i.a.w, along);
                float water = P.y < 6 ? ChumWaterHeight(i.positionOS.xz) : 0;
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P);
                o.uv = float4(i.a.xy, seed, i.a.z); o.color = i.color; o.axis = half4(along, i.b.w);
                ChumMedium(P, water, o.through, o.add);
                return o;
            }

            half4 Noise(float2 uv) { return SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, uv); }

            /// thick: how much of it the eye looks through. Blood swallows light long before it gives any back: a thin veil only darkens what is behind it,
            /// and it is red where there is enough of it. Red light laid thinly over blue water would be violet, and over a dark animal a red lamp.
            half4 InkColor(half thick, half3 light)
            {
                half a = 1 - exp(-thick * 5.4);
                half3 c = lerp(half3(0.27, 0.008, 0.005), half3(0.080, 0.0016, 0.002), saturate(thick * 1.1 - 0.3));
                return half4(c * light * (a * a * 0.92), a);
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
                // Before a body it is thin: a kill is read by its limbs and teeth, not by its cloud.
                fade = saturate((behind - i.positionCS.w) / max(i.uv.w * (kind == INK ? 3.2 : 0.7), 0.05)); fade *= kind == INK ? fade : 1;
            #endif
                half3 sun = _MainLightColor.rgb, sky = ChumAmbient(half3(0, 1, 0)) + _ChumFlash.w * half3(0.18, 0.22, 0.30);     // a little less than the foam on the sea gets
                float depth = i.positionWS.w - P.y;
                if (depth > 0) { half3 k = exp(-_ChumWaterFade.rgb * depth); sun *= k; sky *= k; }
                half4 c = 0;
                if (kind == INK || kind == RIBBON)
                {
                    // Red light is the first to go under water; blood keeps some of it, or it would be black at two metres.
                    half3 light = sky * 1.1 + sun * 0.42; light = lerp(light, ChumLum(light), 0.75) * 1.15;
                    // A cloud right before the eyes would be a red wall: it opens as they come close to it, a large one sooner.
                    half near = saturate((i.positionCS.w - 0.25) / (kind == INK ? 0.5 + 1.6 * i.uv.w : 0.45)), thick;
                    if (kind == INK)
                    {
                        float2 w = Noise(q * 0.13 + seed * 5.1 + CHUM_TIME * 0.004).rg - 0.5, p = q + w * 1.1;
                        half2 n = Noise(p * 0.21 + seed * 9.7).rb; float d = length(p);
                        thick = i.color.a * saturate((1 - r) * 3) * saturate(1.25 - d * 1.35) * (0.15 + 1.7 * n.x * n.x + 0.5 * n.y);
                    }
                    else
                    {
                        // A sheet seen edge on: dense along its rims, torn into threads as it ages.
                        half thin = 1 - i.color.r; float2 w = Noise(float2(q.x * 0.10 + seed * 7, q.y * 0.040 + seed)).rg - 0.5;
                        float x = q.x + w.x * (0.7 + 1.3 * thin), e = abs(x);
                        half2 n = Noise(float2(x * 0.24 + seed * 3, q.y * 0.030 + w.y * 0.1)).rg; half threads = saturate(n.x * 3.0 - 0.95 - 0.75 * thin);
                        thick = i.color.a * saturate((1 - e) * 1.8) * saturate((1 - abs(q.x)) * 5) * (0.06 + 0.45 * i.color.r * i.color.r + 0.16 * e * e + 1.25 * threads * (0.45 + 0.9 * n.y));
                    }
                    // The surface would cut a cloud off in a straight line. It thins out towards it.
                    half under = saturate(depth / min(0.30, 0.10 + 0.35 * i.uv.w)); fade *= under * under * (3 - 2 * under);
                    c = InkColor(thick * near * fade, light);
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
