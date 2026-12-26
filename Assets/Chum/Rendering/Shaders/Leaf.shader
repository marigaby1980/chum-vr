Shader "Chum/Leaf"
{
    Properties
    {
        _Tint ("Tint", Vector) = (1, 1, 1, 1)
        _Glow ("Glow", Vector) = (0, 0, 0, 0)
        _Surface ("Wet, sway, blood, translucency", Vector) = (0, 1, 0, 0.6)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off
        HLSLINCLUDE
        #define CHUM_LEAF 1
        #include "ChumProp.hlsl"
        ENDHLSL

        Pass
        {
            Name "Lit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PropVert
            #pragma fragment PropFrag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            ENDHLSL
        }
        Pass
        {
            Name "Shadow"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PropShadowVert
            #pragma fragment PropDepthFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "Depth"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PropDepthVert
            #pragma fragment PropDepthFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
