// Spray, sheets of water, dust, smoke, flames, sparks, bubbles, chips and blood under water: one mesh of quads, one blend mode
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
            #define SHEET 10
            #define SPRAY 11
            #define SHADE 12
            #define HALO 13

            QuadOut Vert(QuadIn i)
            {
                QuadOut o = (QuadOut)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                int kind = (int)(i.b.w + 0.5);
                float3 along, P; float seed = ChumHash(float2(i.a.w * 3.1, i.b.w + i.a.w));
                if (kind == SHEET || kind == SHADE) { P = i.positionOS.xyz; along = i.b.xyz; seed = i.a.w; }
                else P = ChumBillboard(i.positionOS.xyz, i.a.xy, i.a.z, i.b.xyz, kind == DROP ? 0.55 : kind == SPRAY ? 0.10 : kind == SPARK ? 0.10 : kind == FLAME ? 0.30 : 0, i.a.w, along);
                float water = P.y < 6 ? ChumWaterHeight(i.positionOS.xz) : 0;
                if (kind == SHADE && along.y < -0.5) P.y = min(P.y, water - 0.08); // a raft from below: just under the surface, or the sea hides it
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P);
                o.uv = float4(i.a.xy, seed, i.a.z); o.color = i.color; o.axis = half4(along, i.b.w);
                ChumMedium(P, water, o.through, o.add);
                return o;
            }

            half4 Noise(float2 uv) { return SAMPLE_TEXTURE2D(_ChumNoise, sampler_TrilinearRepeat, uv); }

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
                half3 sun = _MainLightColor.rgb, sky = ChumAmbient(half3(0, 1, 0)) + _ChumFlash.w * half3(0.18, 0.22, 0.30);     // a little less than the foam on the sea gets
                float depth = i.positionWS.w - P.y;
                if (depth > 0) { half3 k = exp(-_ChumWaterFade.rgb * depth); sun *= k; sky *= k; }
                half forward = pow(saturate(dot(-V, _MainLightPosition.xyz)), 5);
                half4 c = 0;
                if (kind == SHADE)
                {
                    // Under something that stands there: q metres from its middle, color its half size, how far the dark reaches, how dark.
                    half2 reach = i.color.rg; half dark = i.color.a;
                    if (i.axis.y < -0.5)
                    {
                        // A raft from below: five round logs to a square, side by side, none quite as long as the next, and light in the cracks. seed is where across the raft.
                        float at = seed / 0.3 + 0.5; half side = abs(frac(at) - 0.5) * 2, near = saturate(1.6 - fwidth(at) * 4);
                        reach.y += (ChumHash(float2(floor(at), sign(q.y))) - 0.7 - side * side * 0.6) * 0.20 * near; dark *= 1 - near * (0.16 * side * side + 0.42 * ChumHash(float2(floor(at + 0.5), 7)) * smoothstep(0.78, 1, side));
                    }
                    half k = saturate(1 - length(max(abs(q) - reach, 0)) / i.color.b);
                    c = half4(0, 0, 0, k * k * (3 - 2 * k) * dark);
                }
                else if (kind == PUFF || kind == SMOKE)
                {
                    half2 n = Noise(q * 0.22 + seed * 7.3).rb, m = Noise(q * 0.55 + seed * 3.1).ra;
                    half dense = saturate((1 - r) * 2) * saturate((n.x * 1.3 + m.x * 0.9 - 0.40 - r * 0.95) * 1.7);     // torn at the edge: no round puffs
                    half lit = 0.55 + 0.45 * saturate(dot(half3(q.x, q.y, 0.4), half3(0.3, 0.8, 0.2)));
                    half a = saturate(dense * 1.35) * i.color.a * fade;
                    half3 l = sky * 0.9 + sun * (0.30 + 0.35 * lit + (kind == PUFF ? 1.1 : 0.3) * forward);
                    c = half4(i.color.rgb * l * a, a);
                }
                else if (kind == DROP)
                {
                    // In flight a drop is a short streak: dark water in the middle, sky along its upper side, bright against the sun.
                    half a = saturate((1 - r) * 3) * i.color.a;
                    half3 l = sky * (0.55 + 0.55 * saturate(0.5 - q.x)) + sun * (0.22 + 1.5 * forward + 0.8 * saturate(1 - length(q - half2(-0.3, 0.45)) * 2.2));
                    // Close by it is a bead of clear water, never quite round: a rim of sky, what is behind it seen through the middle, and one hard glint.
                    float2 b = float2(q.x * (1.12 + 0.42 * (seed - 0.35) * q.y), q.y + 0.16 * sin(q.x * 3 + seed * 40)); half rb = length(b), close = saturate(1.5 - fwidth(q.y) * 9);
                    half rim = smoothstep(0.42, 0.92, rb), glint = saturate(1 - length(b - half2(-0.28, 0.40)) * 3.6), clear = saturate((1 - rb) * 5) * i.color.a;
                    half3 lens = sky * (0.10 + 0.70 * rim * saturate(0.75 - 0.5 * b.x)) + sun * (0.05 + 0.9 * forward * (0.35 + rim) + 0.16 * rim + 2.6 * glint * glint);
                    c = lerp(half4(i.color.rgb * l * a, a * 0.80), half4(i.color.rgb * lens * clear, (0.16 + 0.50 * rim) * clear), close);
                }
                else if (kind == SPRAY)
                {
                    // Many small drops for the price of one quad: each cell may hold one, drawn out along the flight.
                    float2 g = q * float2(7.0, 4.6) + seed * 37, cell = floor(g), f = g - cell - 0.5; float h = ChumHash(cell), j = ChumHash(cell + 7.3);
                    half dot_ = saturate(1.25 - length((f - (float2(j, frac(h * 13.7)) - 0.5) * 0.5) * float2(1, 0.45)) / (0.05 + 0.15 * h * h));
                    half a = saturate(dot_ * 1.6) * step(0.42, j) * saturate((1 - r) * 3) * i.color.a;
                    c = half4(i.color.rgb * (sky * 0.85 + sun * (0.30 + 1.4 * forward)) * a, a * 0.85);
                }
                else if (kind == SHEET)
                {
                    // A curtain of water thrown up. Its texture is pinned to the water (x metres round, y moment of leaving), so it stretches and
                    // tears as the curtain does. color: age, 0 at the lip .. 1 at the foot, distance to the nearer end, strength.
                    half age = i.color.r, foot = i.color.g;
                    float2 u = float2(q.x + (Noise(q * float2(0.12, 0.05) + seed).g - 0.5) * 0.7, q.y);
                    half4 n = Noise(float2(u.x * 0.42, u.y * 0.050 + foot * 0.13) + seed * 5.3), m = Noise(float2(u.x * 1.35, u.y * 0.42 + foot * 0.45) + seed * 2.1);
                    half body = n.r * 0.48 + m.g * 0.52, lace = m.b * 0.6 + n.a * 0.4, edge = saturate(i.color.b * 2.6);
                    half need = 0.08 + 0.46 * age + 0.62 * saturate(1 - foot * 2.4) + 0.55 * (1 - edge) + 0.95 * saturate(foot * 3.4 - 2.4);     // it melts into the sea at its foot
                    half cover = saturate((body - need) * 2.5) * saturate(foot * 2.4 + 0.04);     // the lip is hardly there: it ends in drops, not in a sharp edge like ice
                    half white = saturate(0.30 + (body - need) * -1.2 + lace * 1.15 + age * 0.35 - foot * 0.25);
                    half facing = abs(dot(i.axis.xyz, _MainLightPosition.xyz));
                    half3 bolt = _ChumFlash.w > 0.01 ? ChumFlashOn(i.axis.xyz * (dot(i.axis.xyz, _ChumFlash.xyz) < 0 ? -1 : 1), V) * (0.05 + 0.65 * lace * lace) : 0;
                    half3 foam = half3(0.88, 0.93, 0.95) * (bolt + sky * 0.80 + sun * (0.26 + 0.34 * facing + 0.9 * forward));
                    half3 clear = half3(0.42, 0.72, 0.74) * (sky * 0.55 + sun * (0.10 + 0.9 * forward));
                    // Seen from its edge a curtain would be a splinter of glass, so there it thins out and leaves the word to the drops.
                    half a = cover * lerp(0.42, 0.93, white) * i.color.a * fade * smoothstep(0.06, 0.50, abs(dot(normalize(i.axis.xyz + 1e-4), V)));
                    c = half4(lerp(clear, foam, white) * a, a);
                }
                else if (kind == FLAME)
                {
                    float t = CHUM_TIME;
                    float2 p = float2(q.x, q.y * 0.5 + 0.5);
                    half n = Noise(float2(p.x * 0.20 + seed * 3, p.y * 0.22 - t * 0.75 - seed)).r, m = Noise(float2(p.x * 0.45 - seed, p.y * 0.4 - t * 1.3)).g;
                    float width = lerp(0.95, 0.10, pow(saturate(p.y), 0.8)), x = abs(p.x + (n - 0.5) * 1.1 * p.y) / width;
                    half f = saturate((1 - x) * 1.6) * saturate(1.25 - p.y + (m - 0.6)) * saturate(p.y * 9);
                    f = saturate(f * 1.5 - 0.35 * m) * i.color.a;
                    half3 hot = lerp(half3(0.9, 0.09, 0.01), lerp(half3(1.0, 0.36, 0.05), half3(1.0, 0.78, 0.38), saturate(f * 1.7 - 0.7)), saturate(f * 2));
                    c = half4(hot * f * 6.5 * i.color.rgb, f * 0.35) * fade;
                }
                else if (kind == SPARK) { half f = pow(saturate(1 - r), 1.5) * i.color.a; c = half4(i.color.rgb * f * 14, 0); }
                else if (kind == FLASH) { half f = pow(saturate(1 - r), 2.2) * i.color.a; c = half4(i.color.rgb * f * 10 * fade, f * 0.2); }
                else if (kind == HALO)
                {
                    // Light caught in damp air: bright at the flame and gone long before the rim, or it is a disc and not a glow.
                    half f = exp(-r * 6.5) * saturate((1 - r) * 2.5) * i.color.a;
                    c = half4(i.color.rgb * f * 13 * fade, 0);
                }
                else if (kind == BUBBLE)
                {
                    // Clear in the middle, a soft sheen towards the rim, the bright surface mirrored in its crown. Far ones are only a glint.
                    half tiny = saturate(fwidth(q.y) * 1.6 - 0.35), inside = saturate((1 - r) * 5);
                    half sheen = inside * r * r * r, crown = saturate(1 - length((q - half2(0, 0.52)) * half2(1.0, 2.0)) * 1.5), foot = saturate(1 - length((q + half2(0.1, 0.55)) * half2(1.2, 2.6)) * 1.6);
                    half a = lerp(0.05 * inside + 0.30 * sheen + 0.55 * crown * crown + 0.16 * foot, 0.62 * saturate(1.15 - r), tiny) * i.color.a;
                    c = half4((sky * 1.5 + sun * (0.35 + forward)) * half3(0.75, 0.97, 1.0) * (a * lerp(1.3, 2.4, tiny)), a * 0.55);     // a small one mirrors the whole bright surface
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
                if (kind == HALO) c.rgb += (ChumHash(i.positionCS.xy) - 0.5) * min(c.rgb, 0.004); // its last faint light would end in coloured rings
                return c;
            }
            ENDHLSL
        }
    }
}
