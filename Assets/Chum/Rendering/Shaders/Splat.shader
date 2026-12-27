// Blood that has landed. The mesh already lies on the logs and planks and stops at their gaps (GoreDraw.Splats); shapes, thickness and
// slope come from Materials/Fx/splats. Wet and dark red at first, brown and matt later.
Shader "Chum/Splat"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Geometry+460" }
        Cull Off ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Splat"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "ChumFx.hlsl"
            TEXTURE2D(_ChumSplats);

            // color: wetness, x and z of the direction the picture's x axis has in the world; a: place in the picture (-1..1), shape; b: normal
            struct Out { float4 positionCS : SV_POSITION; float4 positionWS : TEXCOORD0; float3 uv : TEXCOORD1; half3 normal : TEXCOORD2; half3 side : TEXCOORD3; half3 through : TEXCOORD4; half3 add : TEXCOORD5; UNITY_VERTEX_OUTPUT_STEREO };

            Out Vert(QuadIn i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 P = i.positionOS.xyz;
                float water = P.y < 6 ? ChumWaterHeight(P.xz) : 0;
                o.positionWS = float4(P, water); o.positionCS = TransformWorldToHClip(P);
                // Bark is rougher than the round log the mesh follows: win against whatever is less than two centimetres in front.
                float4 nearer = TransformWorldToHClip(P + normalize(_WorldSpaceCameraPos - P) * 0.02); o.positionCS.z = nearer.z / nearer.w * o.positionCS.w;
                float shape = i.a.w; o.uv = float3((float2(fmod(shape, 4), floor(shape / 4)) + 0.5 + i.a.xy * 0.49) / float2(4, 2), i.color.r);
                o.normal = i.b.xyz; o.side = half3(i.color.g, 0, i.color.b);
                ChumMedium(P, water, o.through, o.add);
                return o;
            }

            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 t = SAMPLE_TEXTURE2D(_ChumSplats, sampler_TrilinearRepeat, i.uv.xy);
                float edge = max(fwidth(t.g), 0.02);
                half cover = saturate((t.g - 0.5) / edge + 0.5);
                clip(cover - 0.01);
                half wet = i.uv.z, thick = t.r;
                half3 n = normalize(i.normal), x = normalize(i.side - n * dot(i.side, n)), y = cross(x, n);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS.xyz);
                ChumSurface s = (ChumSurface)0;
                half2 slope = (t.ba * 2 - 1) * lerp(1.0, 5.0, wet);
                s.normal = normalize(n + x * slope.x + y * slope.y);
                // Thin films soak into the wood and stay redder; a pool is nearly black in the middle.
                s.albedo = lerp(lerp(half3(0.100, 0.022, 0.012), half3(0.040, 0.010, 0.007), thick), lerp(half3(0.260, 0.006, 0.007), half3(0.080, 0.002, 0.003), thick), wet);
                s.smoothness = lerp(0.20, lerp(0.42, 0.86, saturate(thick * 1.6)), wet); s.occlusion = lerp(0.8, 0.55, wet);
                half3 c = ChumLight(s, i.positionWS.xyz, V, i.positionWS.w);
                return half4(ChumFinish(c * i.through + i.add), cover * lerp(0.80, 0.97, saturate(thick * 2)));
            }
            ENDHLSL
        }
    }
}
