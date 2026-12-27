// A dead monster under the knife: its hide close up, and everything that lies under it. Models: Tools/art/creatures/cuts.py.
Shader "Chum/Carcass"
{
    Properties
    {
        [NoScaleOffset] _AlbedoTex ("Albedo, fur mask", 2D) = "white" {}
        [NoScaleOffset] _NormalTex ("Normal", 2D) = "bump" {}
        [NoScaleOffset] _MaskTex ("Metal, occlusion, thin skin, smoothness", 2D) = "grey" {}
        [NoScaleOffset] _GlowTex ("Glow", 2D) = "black" {}
        _Fur ("Fur colour, 1 = has fur", Vector) = (0, 0, 0, 0)
        _Look ("Eye glow, gland glow, wetness, blood", Vector) = (0, 0, 0, 0)
        _Look2 ("Flush, strip, born, wound count", Vector) = (0, 0, 0, 0)
        _GlowTint ("Glow colour", Vector) = (1, 1, 1, 1)
        _Body ("Trunk radius, tiles of scales round it", Vector) = (0.28, 10, 0, 0)
        [HideInInspector] _Wound0 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound1 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound2 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound3 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound4 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound5 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound6 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Wound7 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WoundAge0 ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WoundAge1 ("", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Back
        HLSLINCLUDE
        #define CHUM_CARCASS 1
        #include "ChumCreature.hlsl"
        ENDHLSL

        Pass
        {
            Name "Lit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CreatureVert
            #pragma fragment CreatureFrag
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
            #pragma vertex CreatureShadowVert
            #pragma fragment CreatureDepthFrag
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
            #pragma vertex CreatureDepthVert
            #pragma fragment CreatureDepthFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
