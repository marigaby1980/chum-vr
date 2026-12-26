// On the lens: drops of blood and water that slide off, a danger pulse and comfort vignette at the edge, fades.
// The mesh is in view units (-1..1 across the picture), so it needs no camera. TEXCOORD0: corner, seed, age; COLOR: colour, strength.
// Kind in TEXCOORD1.x: 0 fade, 1 edge, 2 drop.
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
                float2 p = i.positionOS.xy;
                if (i.b.x > 1.5) p.y *= abs(UNITY_MATRIX_P._m11 / UNITY_MATRIX_P._m00) * 1;
                o.positionCS = float4(p.x, p.y * _ProjectionParams.x, UNITY_NEAR_CLIP_VALUE, 1);
                o.color = i.color; o.a = i.a; o.kind = i.b.x;
                return o;
            }
            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (i.kind < 0.5) return i.color;
                if (i.kind < 1.5) { half e = saturate((length(i.a.xy) - i.a.z) / max(i.a.w, 0.01)); return half4(i.color.rgb, i.color.a * e * e * (3 - 2 * e)); }
                // A drop with a thin run behind it, thick at the rim where the light bends.
                float2 q = i.a.xy; half n = SAMPLE_TEXTURE2D(_ChumNoise, sampler_LinearRepeat, q * 0.12 + i.a.z).r;
                float r = length(float2(q.x, q.y * (q.y > 0 ? 0.55 : 1.15))) + (n - 0.5) * 0.45;
                half body = saturate((0.62 - r) * 9), rim = saturate(1 - abs(r - 0.52) * 9), shine = saturate(1 - length(q - half2(-0.18, -0.02)) * 6);
                half3 c = i.color.rgb * (0.55 + 0.9 * saturate(q.y * -0.8 + 0.3)) * (ChumAmbient(half3(0, 1, 0)) + 0.35 * _MainLightColor.rgb) + shine * 0.6 * ChumAmbient(half3(0, 1, 0));
                return half4(ChumFinish(c * (1 - 0.45 * rim)), body * i.color.a * (0.62 + 0.38 * rim));
            }
            ENDHLSL
        }
    }
}
