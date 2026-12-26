// Stands in for the last step of URP's UberPost pass: exposure, bloom, ACES, sRGB and dithering, using URP's own functions.
// (The real pass also applies a colour grading LUT, which is the identity in our volume profile.)
Shader "Preview/Final"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            Name "Final"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _TONEMAP_ACES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Filtering.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D_X(_Bloom_Texture);
            float4 _Bloom_Texture_TexelSize;
            float4 _Bloom_Params;    // intensity, tint rgb
            float4 _PreviewPost;     // exposure, vignette intensity, vignette smoothness, bloom on
            #define _TONEMAP_NEUTRAL 0
            half3 Tone(half3 c)
            {
            #if _TONEMAP_ACES
                return saturate(AcesTonemap(unity_to_ACES(c)));
            #else
                return saturate(c);
            #endif
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                if (_PreviewPost.w > 0.5)
                {
                    half3 bloom = SampleTexture2DBicubic(TEXTURE2D_X_ARGS(_Bloom_Texture, sampler_LinearClamp), uv, _Bloom_Texture_TexelSize.zwxy, (1.0).xx, 0).rgb;
                    c += bloom * _Bloom_Params.x * _Bloom_Params.yzw;
                }
                c *= _PreviewPost.x;
                if (_PreviewPost.y > 0)
                {
                    float2 d = abs(uv - 0.5) * _PreviewPost.y;
                    d.x *= _ScreenParams.x / _ScreenParams.y;
                    c *= pow(saturate(1.0 - dot(d, d)), _PreviewPost.z);
                }
                c = Tone(c);
                c = LinearToSRGB(c);
                float n = frac(52.9829189 * frac(dot(floor(input.positionCS.xy), float2(0.06711056, 0.00583715))));
                return half4(c + (n - 0.5) / 255.0, 1);
            }
            ENDHLSL
        }
    }
}
