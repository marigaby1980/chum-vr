// On the lens: blood that runs down and dries, a danger pulse and comfort blinders at the edge, fades.
// The mesh is in view units (-1..1 across the picture), so it needs no camera. COLOR: colour, strength. TEXCOORD0: corner, then what the kind needs.
// Kind in TEXCOORD1.x: 0 fade, 1 edge (from, over), 2 drop, 3 splash (seed, age 0..1); half the size in TEXCOORD1.yz.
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
                if (i.b.x > 1.5) p = p - i.a.xy * i.b.yz + i.a.xy * i.b.yz * float2(1, abs(UNITY_MATRIX_P._m11 / UNITY_MATRIX_P._m00)) + ahead + near;   // as wide as high, whatever the picture's shape
                else if (i.b.x > 0.5) o.a.xy = p - ahead;
                o.positionCS = float4(p.x, p.y * _ProjectionParams.x, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }

            half Noise(float2 at) { return SAMPLE_TEXTURE2D(_ChumNoise, sampler_LinearRepeat, at).r - 0.5; }

            // How thick the blood lies: 0 at the rim, 1 in the middle of a drop.
            float Drop(float2 q, float seed)
            {
                half n = Noise(q * 0.10 + seed * 7.3), m = Noise(q * 0.31 + seed * 3.7);
                float body = 1 - length((q - float2(0, -0.42)) / float2(0.50, 0.42)) + n * 0.7 + m * 0.3;
                float up = saturate((q.y + 0.42) / 1.35), wide = 0.16 * (1 - up) * (1 - up) + 0.045, x = q.x - n * 0.35 * up;    // the run it left on its way down
                float run = min((1 - abs(x) / wide) * 0.45, (0.98 - up) * 1.6) * step(-0.42, q.y) - 0.12 * step(0.16, m) * up;
                return max(body, run);
            }

            float Join(float a, float b) { float h = saturate(0.5 + (a - b) / 0.5); return lerp(b, a, h) + 0.25 * h * (1 - h); }

            // A gob that burst on the glass: a ragged middle, arms that end in drops, and what is too heavy to stay runs down.
            float Splash(float2 q, float seed, float age)
            {
                half n = Noise(q * 0.13 + seed * 2.9), m = Noise(q * 0.47 + seed * 6.1); q += float2(n, Noise(q.yx * 0.11 + seed * 4.3)) * 0.16;
                float thick = (0.40 - length(q * float2(0.92, 1.1))) * 2.0 + n * 1.5 + m * 0.5;
                for (int k = 0; k < 10; k++)
                {
                    float h = frac(seed * 31.7 + k * 0.754), b = frac(seed * 47.3 + k * 0.283), a = 0.628 * (k + 1.1 * frac(seed * 17.3 + k * 0.618)), far = 0.44 + 0.46 * h, size = 0.022 + 0.085 * b * b; float2 d; sincos(a, d.y, d.x);
                    float along = dot(q, d), side = dot(q, float2(-d.y, d.x)), t = saturate(along / far);
                    float arm = b > 0.45 && along > 0 && along < far ? (1 - abs(side) / (0.17 * (1 - t) * (1 - t) + 0.007)) * (0.46 - 0.30 * t) : -1;   // some gobs flew off without a thread
                    thick = Join(thick, max(arm, (1 - length(float2((along - far) / (1.4 + 1.4 * h), side)) / size) * 0.75));
                }
                for (int j = 0; j < 3; j++)
                {
                    float h = frac(seed * 23.1 + j * 0.382), x = q.x - (j - 1 + h - 0.5) * 0.17, to = -0.30 - (0.25 + 0.45 * h) * saturate(age * 3);
                    thick = Join(thick, max(q.y < 0 && q.y > to ? (1 - abs(x) / 0.030) * 0.34 : -1, (1 - length(float2(x, (q.y - to) / 1.4)) / 0.055) * 0.6));
                }
                return thick + m * 0.22;
            }

            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (i.kind < 0.5) return i.color;
                if (i.kind < 1.5) { half e = saturate((length(i.a.xy) - i.a.z) / max(i.a.w, 0.01)); return half4(i.color.rgb, i.color.a * e * e * (3 - 2 * e)); }
                // It dries from the rim inwards instead of fading, and covers what is behind it: half transparent blood looks like pink jelly.
                float thick = i.kind < 2.5 ? Drop(i.a.xy, i.a.z) : Splash(i.a.xy, i.a.z, i.a.w); thick -= i.a.w * i.a.w * 1.1;
                half cover = saturate(thick / max(fwidth(thick) * 1.5, 0.03)), deep = saturate(thick * 2.4);
                float2 g = float2(ddx(thick), ddy(thick)) / max(abs(float2(ddx(i.a.x), ddy(i.a.y))), 1e-4); half3 n = normalize(half3(-g.x, g.y * _ProjectionParams.x, 1.6));
                half3 sky = ChumAmbient(half3(0, 1, 0)), light = sky + 0.35 * _MainLightColor.rgb;
                half3 c = lerp(half3(0.34, 0.010, 0.008), half3(0.050, 0.0010, 0.0012), deep) * light + (i.kind < 2.5 ? 0.55 * pow(saturate(dot(n, half3(-0.36, 0.48, 0.80))), 40) : 0.05 * pow(saturate(dot(n, half3(-0.36, 0.48, 0.80))), 6)) * light;
                return half4(ChumFinish(c), cover * (0.93 + 0.05 * deep));
            }
            ENDHLSL
        }
    }
}
