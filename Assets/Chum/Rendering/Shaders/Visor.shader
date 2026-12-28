// On the lens: blood that runs down and dries, a danger pulse and comfort blinders at the edge, fades.
// The mesh is in view units (-1..1 across the picture), so it needs no camera. COLOR: colour, strength. TEXCOORD0: corner, then what the kind needs.
// Kind in TEXCOORD1.x: 0 fade, 1 edge (from, over), 2 drop, 3 splash, 4 wisp of blood in water (seed, age 0..1), 5 haze (clock); half the size in TEXCOORD1.yz.
Shader "Chum/Visor"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Overlay" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Visor"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #include "ChumCore.hlsl"
            struct In { float4 positionOS : POSITION; half4 color : COLOR; float4 a : TEXCOORD0; float4 b : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 a : TEXCOORD0; float kind : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Out Vert(In i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // In a headset the middle of each eye's picture is not straight ahead, and it is another direction for each eye. Whatever has a place has to be
                // put where both eyes look, or it is seen double: the blinders straight ahead and far away, drops as if they hung 0.7 m from the face.
                float2 p = i.positionOS.xy, ahead = 0, near = 0;
                #if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
                ahead = -float2(UNITY_MATRIX_P._m02, UNITY_MATRIX_P._m12 * _ProjectionParams.x);
                near = float2((unity_StereoEyeIndex == 0 ? 0.0315 : -0.0315) / 0.7 * UNITY_MATRIX_P._m00, 0);
                #endif
                o.color = i.color; o.a = i.a; o.kind = i.b.x;
                if (i.b.x > 1.5 && i.b.x < 4.5) p = p - i.a.xy * i.b.yz + i.a.xy * i.b.yz * float2(1, abs(UNITY_MATRIX_P._m11 / UNITY_MATRIX_P._m00)) + ahead + near;   // as wide as high, whatever the picture's shape
                else if (i.b.x > 0.5) o.a.xy = p - ahead;
                o.positionCS = float4(p.x, p.y * _ProjectionParams.x, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }

            half Noise(float2 at) { return SAMPLE_TEXTURE2D(_ChumNoise, sampler_LinearRepeat, at).r - 0.5; }
            // How thick the blood lies: 0 at the rim, 1 in the middle of a drop.
            float Drop(float2 q, float seed)
            {
                half n = Noise(q * 0.06 + seed * 7.3); float2 r = (q - float2(n * 0.25, -0.46)) / float2(0.46, 0.42);
                float up = saturate((q.y + 0.46) / (0.75 + 0.6 * frac(seed * 13.7))), x = q.x - n * (0.25 + 0.4 * up), wide = 0.30 * (1 - up) * (1 - up) + 0.055;   // round below, and drawn out to where it ran from
                float bead = 1 - dot(r, r), run = (1 - x * x / (wide * wide)) * 0.42 * (1 - up) * step(-0.46, q.y);
                return max(bead, run);
            }

            float Join(float a, float b) { float h = saturate(0.5 + (a - b) / 0.5); return lerp(b, a, h) + 0.25 * h * (1 - h); }

            // A gob that burst on the glass: a torn middle, spikes where it flew apart, drops that flew further, and what is too heavy to stay runs down.
            float Splash(float2 q, float seed, float age)
            {
                half n = Noise(q * 0.13 + seed * 2.9), m = Noise(q * 0.47 + seed * 6.1); q += float2(n, Noise(q.yx * 0.11 + seed * 4.3)) * 0.22;
                float round = length(q * float2(0.92, 1.1)), way = atan2(q.y, q.x), spike = 0;
                [unroll] for (int s = 0; s < 3; s++) { float w = 0.5 + 0.5 * cos(way * (5 + 4 * s) + seed * (40 + 23 * s)); w *= w; spike += w * w * w * (0.50 - 0.13 * s); }
                spike *= smoothstep(0.08, 0.36, round);     // they grow out of a round middle: the angle means nothing there, and showed as creases that met in a point
                float thick = (0.34 + 0.22 * spike * (0.5 + frac(seed * 9.1)) - round) * 2.2 + n * 1.5 + m * 0.35;
                for (int k = 0; k < 9; k++)
                {
                    float h = frac(seed * 31.7 + k * 0.754), b = frac(seed * 47.3 + k * 0.283), a = 0.698 * (k + 1.1 * frac(seed * 17.3 + k * 0.618)), far = 0.50 + 0.44 * h, size = 0.016 + 0.070 * b * b * b; float2 d; sincos(a, d.y, d.x);
                    float along = dot(q, d), side = dot(q, float2(-d.y, d.x)); thick = Join(thick, (1 - length(float2((along - far) / (1 + 0.9 * h), side)) / size) * 0.75);
                }
                for (int j = 0; j < 3; j++)
                {
                    float h = frac(seed * 23.1 + j * 0.382), x = q.x - (j - 1 + h - 0.5) * 0.17, to = -0.22 - (0.20 + 0.50 * h * h) * saturate(age * 3), w = 0.020 + 0.022 * h;
                    thick = Join(thick, max(q.y < 0 && q.y > to ? (1 - x * x / (w * w)) * 0.30 : -1, (1 - length(float2(x, (q.y - to) / 1.5)) / (w * 1.6)) * 0.6));
                }
                return thick;
            }

            // Blood in the water before the eyes, as Chum/Ink has it: a wisp by itself, or all round the rim.
            half Smoke(float2 q, float seed, float t)
            {
                float2 w = float2(Noise(q * 0.13 + seed * 5.1 + t * 0.013), Noise(q.yx * 0.12 + seed * 3.7 - t * 0.010)); half n = Noise((q + w * 1.1) * 0.21 + seed * 9.7) + 0.5, m = Noise((q + w * 0.6) * 0.09 + seed * 2.3) + 0.5;
                return 1.7 * n * n + 0.5 * m;
            }

            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (i.kind < 0.5) return i.color;
                if (i.kind < 1.5) { half e = saturate((length(i.a.xy) - i.a.z) / max(i.a.w, 0.01)); return half4(i.color.rgb, i.color.a * e * e * (3 - 2 * e)); }
                half3 sky = ChumAmbient(half3(0, 1, 0)), light = sky + 0.35 * _MainLightColor.rgb;
                if (i.kind > 3.5)
                {
                    half thick;
                    if (i.kind > 4.5) { float2 q = i.a.xy; q.x *= abs(UNITY_MATRIX_P._m11 / UNITY_MATRIX_P._m00); float r = length(i.a.xy); half smoke = Smoke(q * 1.6, 0.37, i.a.z); half rim = smoothstep(0.42, 1.30, r + (smoke - 0.55) * 0.42); thick = i.color.a * rim * (0.35 + 1.1 * smoke); }
                    else { half young = saturate(i.a.w * 7) * (1 - i.a.w) * (1 - i.a.w); float r = length(i.a.xy); thick = young * saturate((1 - r) * 2.2) * Smoke(i.a.xy, i.a.z, i.a.w * 3) * 0.85; }
                    half a = 1 - exp(-thick * 4.4); half3 red = lerp(half3(0.27, 0.008, 0.005), half3(0.075, 0.0015, 0.002), saturate(thick * 1.1)); light = lerp(light, ChumLum(light), 0.8) * 0.7;
                    return half4(ChumFinish(red * light * a * 0.85), a * 0.92);    // thin it only darkens, as in Chum/Ink
                }
                // It dries from the rim inwards instead of fading, and covers what is behind it: half transparent blood looks like pink jelly.
                float thick = i.kind < 2.5 ? Drop(i.a.xy, i.a.z) : Splash(i.a.xy, i.a.z, i.a.w); thick -= i.a.w * i.a.w * 1.1;
                half cover = saturate(thick / max(fwidth(thick) * 1.5, 0.03)), deep = saturate(thick * (i.kind < 2.5 ? 1.4 : 1.9));
                // A little paler where it lies thin, a dark line where it has begun to dry at the rim, and one glint on each drop. No shading from its
                // slope: that needs neighbouring pixels, and shows them as squares.
                half rim = saturate(1 - abs(thick - 0.045) * 22) * 0.45, old = saturate(i.a.w * 1.6); float2 g = (i.a.xy - float2(-0.17, -0.27)) / float2(0.11, 0.13); half glint = i.kind < 2.5 ? saturate(1.3 - dot(g, g)) * 0.35 * (1 - old) : 0;
                half3 c = lerp(half3(0.34, 0.010, 0.008), half3(0.085, 0.0014, 0.0016), deep) * (1 - rim * (0.5 + 0.5 * old)) * lerp(1, 0.6, old) * light + glint * light;
                return half4(ChumFinish(c), cover * lerp(0.86, 0.98, saturate(thick * 5)));
            }
            ENDHLSL
        }
    }
}
