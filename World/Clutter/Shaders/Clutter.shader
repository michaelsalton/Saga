Shader "Saga/Clutter"
{
    Properties
    {
        [ToggleOff(_RECEIVE_SHADOWS_OFF)] _ReceiveShadows ("Receive Shadows", Float) = 1

        [Enum(Front, 2, Back, 1, Both, 0)] _Cull ("Render Face", Float) = 2
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clipping", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5

        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1.0, 1.0, 1.0, 1)

        [Normal] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _ORMMap ("ORM (R=AO G=Rough B=Metal)", 2D) = "white" {}
        _Roughness ("Roughness",  Range(0, 1)) = 0.7
        _Metallic ("Metallic",   Range(0, 1)) = 0
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1

        [ToggleOff(_SPECULAR_AA_OFF)] _SpecularAA ("Specular Anti-Aliasing", Float) = 1
        [ToggleOff(_MULTISCATTER_OFF)] _MultiScatter ("Multiple Scattering Compensation", Float) = 1
        [ToggleOff(_ENERGY_BALANCE_OFF)] _EnergyBalance ("Diffuse/Specular Energy Balance", Float) = 1
        [ToggleOff(_SPECULAR_OCCLUSION_OFF)] _SpecularOcclusion ("Specular/Horizon Occlusion", Float) = 1

        [ToggleOff] _EnvironmentReflections ("Environment Reflections", Float) = 1

        [Header(Variation)]
        _BrightnessVariation ("Brightness Variation", Range(0, 0.5)) = 0.15
    }

    SubShader
    {
        // no AlwaysRenderMotionVectors and no MotionVectors pass: pebbles don't move, so URP's camera motion vectors, reprojected from depth, are already exact for them
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        LOD 100

        // Standard's passes, each naming the setup that loads a pebble's matrix from _ClutterInstances; target 4.5 for the StructuredBuffer read; no Meta pass (not lightmapped)
        HLSLINCLUDE
        #include "Packages/com.saltbox.saga/World/Clutter/Shaders/ClutterInput.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma instancing_options procedural:SagaClutterSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardForwardPass.hlsl"
            ENDHLSL
        }

        // only drawn for layers that cast shadows; off by default, since a pebble's shadow is a couple of cascade texels and shimmers
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma instancing_options procedural:SagaClutterSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ZTest LEqual
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma instancing_options procedural:SagaClutterSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardDepthOnlyPass.hlsl"
            ENDHLSL
        }

        // SSAO and SSGI read these normals, which is where a pebble's contact darkening comes from with its shadow off
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma instancing_options procedural:SagaClutterSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
