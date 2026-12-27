// Every board, text included, in one draw call. The vertex layout is described in Presentation/Contracts/UiMesh.cs.
Shader "Chum/Ui"
{
    Properties { [NoScaleOffset] _MainTex ("Atlas", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Ui"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #include "ChumCore.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct In
            {
                float4 positionOS : POSITION; float4 local : TEXCOORD0; float4 shape : TEXCOORD1; float4 atlas : TEXCOORD2; float4 fill : TEXCOORD3; float4 edge : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Out
            {
                float4 positionCS : SV_POSITION; float4 local : TEXCOORD0; float4 shape : TEXCOORD1; float4 atlas : TEXCOORD2; half4 fill : TEXCOORD3; half4 edge : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Out Vert(In i)
            {
                Out o = (Out)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // What stands out from the board leans in towards a reader half a metre away, so it stays over its cell at the edges too.
                i.positionOS.xy *= 1 + i.positionOS.z * 1.9;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.local = i.local; o.shape = i.shape; o.atlas = i.atlas; o.fill = i.fill; o.edge = i.edge;
                return o;
            }

            float Box(float2 p, float2 half_, float r) { r = min(r, min(half_.x, half_.y)); float2 q = abs(p) - half_ + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }
            half4 Over(half4 top, half4 under) { half a = top.a + under.a * (1 - top.a); return half4((top.rgb * top.a + under.rgb * under.a * (1 - top.a)) / max(a, 1e-4), a); }

            half4 Frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                int kind = (int)(i.shape.w + 0.5);
                half4 c = 0;
                float2 p = i.local.xy, h = i.local.zw;
                float px = max(length(fwidth(p)) * 0.7071, 1e-6);                 // metres in one pixel
                if (kind == 1 || kind == 2)
                {
                    half d = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.atlas.xy).r;
                    c = half4(i.fill.rgb, i.fill.a * saturate((d - 0.5) / max(fwidth(d), 1e-4) + 0.5));
                    if (i.shape.z > 0) c = Over(c, half4(i.edge.rgb, i.edge.a * i.shape.z * smoothstep(0.05, 0.45, d)));
                }
                else if (kind == 3)
                {
                    float r = length(p), a = frac(atan2(p.x, p.y) * (0.5 * INV_PI) + 1);
                    half on = saturate((h.x - r) / px + 0.5) * saturate((r - h.x + i.shape.y) / px + 0.5);
                    float cut = px / max(r, 1e-4) * (0.5 * INV_PI);
                    half full = i.atlas.z >= 0.999 ? 1 : i.atlas.z <= 0.001 ? 0 : saturate((i.atlas.z - a) / cut + 0.5) * saturate(a / cut + 0.5);
                    c = lerp(i.edge, i.fill, full); c.a *= on;
                }
                else if (kind == 4)
                {
                    half full = saturate((i.atlas.z * 2 * h.x - h.x - p.x) / px + 0.5);
                    c = lerp(i.edge, i.fill, i.atlas.z >= 0.999 ? 1 : full); c.a *= saturate(0.5 - Box(p, h, i.shape.x) / px);
                }
                else
                {
                    float d = Box(p, h, i.shape.x);
                    half inside = saturate(0.5 - d / px);
                    c = half4(i.fill.rgb, i.fill.a * inside);
                    if (i.shape.y > 0) c = Over(half4(i.edge.rgb, i.edge.a * inside * saturate((d + i.shape.y) / px + 0.5)), c);
                    if (i.shape.z > 0) c = Over(c, half4(i.edge.rgb, i.edge.a * i.shape.z * exp(-max(d, 0) / 0.0045)));
                }
                if (((uint)(i.atlas.w + 0.5) & 16u) != 0) c.rgb *= 0.85 + 0.15 * sin(_Time.y * 4);
                clip(c.a - 0.002);
                // Boards are lit from within: they must read the same at noon and in a storm. On desktop the film curve comes
                // later and would crush the slate to black, so hand it whatever comes out as the colour that was meant: the inverse of the fit in
                // URP's AcesTonemap, with white eased down to just under where bloom begins.
                #if defined(CHUM_DESKTOP)
                float3 want = c.rgb * (1 - 0.22 * c.rgb), qa = 278.5085 - 293.6045 * want, qb = 10.7772 - 88.7122 * want;
                c.rgb = (half3)((sqrt(qb * qb + 322.7556 * qa * want) - qb) / (2 * qa));
                #endif
                return c;
            }
            ENDHLSL
        }
    }
}
