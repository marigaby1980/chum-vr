// Falling rain in three depths, wrapped round the eye like the motes: single drops close by, and further out cards that carry
// several thinner streaks each, all leaning with one wind. One quad in ten is spray that the wind tears off breaking crests.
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
                float3 seed = i.positionOS.xyz, eye = _WorldSpaceCameraPos; float draw = frac(seed.x * 57.31 + seed.z * 13.77);
                int kind = draw < 0.38 ? 0 : draw < 0.68 ? 1 : draw < 0.90 ? 2 : 3;
                float2 wind = _ChumWind.xy * _ChumWind.z;
                half amount = saturate(_ChumTime.z * 2 - 0.8), show, alpha;
                float3 P, up, side; float2 size; float count;
                if (kind < 3)
                {
                    float3 box = kind == 0 ? float3(7, 6, 7) : kind == 1 ? float3(16, 11, 16) : float3(34, 20, 34);
                    float3 fall = float3(wind.x * 0.40, -10.5, wind.y * 0.40);
                    P = (frac(seed + (fall * CHUM_TIME - eye) / box) - 0.5) * box + eye;
                    float far = distance(P, eye);
                    up = normalize(-fall); side = normalize(cross(up, eye - P));
                    size = kind == 0 ? float2(0.006, 0.085 + 0.05 * seed.y) : kind == 1 ? float2(0.10, 0.20) : float2(0.42, 0.42);
                    count = kind == 0 ? 1 : kind == 1 ? 3 : 7;
                    show = step(i.color.a, amount) * saturate((box.x * 0.5 - far) * 0.6) * saturate(far * 1.4 - 0.5) * step(_ChumEye.x - 0.3, P.y);
                    alpha = kind == 0 ? 0.30 : kind == 1 ? 0.21 : 0.14;
                }
                else
                {
                    // Spray: only where a crest is breaking right now.
                    const float box = 44;
                    float2 at = (frac(seed.xz + (wind * 0.45 * CHUM_TIME - eye.xz) / box) - 0.5) * box + eye.xz;
                    float pinch, lost; ChumWaveNormal(at, 1, 0, pinch, lost);
                    half torn = smoothstep(0.20, 0.46, pinch);
                    P = float3(at.x, ChumWaterHeight(at) + 0.02 + 0.14 * seed.y * torn, at.y);
                    up = normalize(float3(_ChumWind.x, 0.10, _ChumWind.y)); side = normalize(cross(up, eye - P));
                    size = float2(0.030 + 0.045 * seed.y, 0.7 + 1.0 * i.color.a) * (0.5 + 0.5 * torn); P += up * (size.y * 0.8);     // thin, and all of it downwind of the lip it is torn from
                    count = 0; show = torn * amount * saturate(distance(at, eye.xz) * 0.5 - 0.9) * saturate((box * 0.5 - distance(at, eye.xz)) * 0.3); alpha = 0.42;
                }
                float3 at3 = P;
                P += (side * (i.a.x * size.x) + up * (i.a.y * size.y)) * step(0.001, show);
                o.positionCS = TransformWorldToHClip(P); o.positionWS = float4(P, 0); o.uv = float4(i.a.xy, count, frac(seed.y * 91.7)); o.axis = half4(0.0013 * count / (2 * size.x), 0, 0, 0);
                half3 light = ChumAmbient(half3(0, 1, 0)) * 1.25 + _ChumFlash.w * half3(0.36, 0.45, 0.66);
                for (int k = 0; k < (int)_ChumLightCount.x; k++) { float3 q = _ChumLightPos[k].xyz - at3; float d2 = dot(q, q); light += _ChumLightColor[k].rgb * saturate(1 - d2 * _ChumLightPos[k].w) / (d2 + 0.6) * 0.9; }
                o.color = half4(light, alpha * show);
                return o;
            }

            half4 Frag(QuadOut i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float n = max(i.uv.z, 1), c = (i.uv.x * 0.5 + 0.5) * n, px = max(fwidth(c), 1e-4);
                half puff = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, i.uv.xy * float2(0.16, 0.07) + i.uv.w * 7).r;
                half a;
                if (i.uv.z > 0.5)
                {
                    float id = floor(c), at = 0.25 + 0.5 * ChumHash(float2(id, i.uv.w * 91)), lift = (ChumHash(float2(id + 7, i.uv.w * 37)) - 0.5) * (n > 1.5 ? 0.9 : 0);
                    // Never thinner than a pixel: further out a streak gets fainter instead of breaking into dots.
                    float wide = max(i.axis.x, px * 0.75);
                    a = saturate(1 - abs(c - id - at) / wide) * max(saturate(i.axis.x / wide), 0.45);
                    float t = abs(i.uv.y - lift) / (n > 1.5 ? 0.5 : 1);
                    a *= saturate(1 - t * t);
                }
                else
                {
                    // Torn water, not balls of mist: flecks that thin out towards the ends.
                    half fleck = SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, i.uv.xy * float2(0.16, 0.95) + i.uv.w * 13).g;
                    a = saturate(1 - dot(i.uv.xy, i.uv.xy)); a *= a * saturate(puff * 2.2 - 0.65) * saturate(fleck * 3.4 - 1.35);
                }
                a *= i.color.a;
                return half4(ChumFinish(i.color.rgb) * a, a * 0.6);
            }
            ENDHLSL
        }
    }
}
