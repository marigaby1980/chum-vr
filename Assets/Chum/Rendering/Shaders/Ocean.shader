Shader "Chum/Ocean"
{
    Properties
    {
        _Foam ("Foam on crests, on the shore", Vector) = (1, 1, 0, 0)
    }
    SubShader
    {
        // Before everything else that is transparent, so spray and boards sort against a sea that has written its depth.
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-400" }
        Pass
        {
            Name "Sea"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex OceanVert
            #pragma fragment OceanFrag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "ChumOcean.hlsl"
            ENDHLSL
        }
    }
}
