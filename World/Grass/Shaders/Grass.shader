Shader "Saga/Grass"
{
    Properties
    {
        [ToggleOff(_RECEIVE_SHADOWS_OFF)] _ReceiveShadows ("Receive Shadows", Float) = 1

        // cards are seen from both sides
        [Enum(Front, 2, Back, 1, Both, 0)] _Cull ("Render Face", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clipping", Float) = 1
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5

        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1.0, 1.0, 1.0, 1)

        _Roughness ("Roughness",  Range(0, 1)) = 0.5

        [ToggleOff(_SPECULAR_AA_OFF)] _SpecularAA ("Specular Anti-Aliasing", Float) = 1
        [ToggleOff(_MULTISCATTER_OFF)] _MultiScatter ("Multiple Scattering Compensation", Float) = 1
        [ToggleOff(_ENERGY_BALANCE_OFF)] _EnergyBalance ("Diffuse/Specular Energy Balance", Float) = 1
        [ToggleOff(_SPECULAR_OCCLUSION_OFF)] _SpecularOcclusion ("Specular/Horizon Occlusion", Float) = 1

        [ToggleOff] _EnvironmentReflections ("Environment Reflections", Float) = 1


        [Header(Variation)]
        _DryTint ("Dry Tint", Color) = (1.0, 0.85, 0.55, 1)
        _DryAmount ("Dry Amount", Range(0, 1)) = 0.5
        _DryPatchSize ("Dry Patch Size (m)", Float) = 6
        _BrightnessVariation ("Brightness Variation", Range(0, 0.5)) = 0.1

        [Header(Translucency)]
        _TransmissionTint ("Transmission Tint", Color) = (1.0, 1.0, 0.6, 1)
        _TransmissionScale ("Transmission Strength", Range(0, 4)) = 1
        _TransmissionPower ("Transmission Focus", Range(1, 16)) = 4
        _TransmissionDistortion ("Transmission Distortion", Range(0, 1)) = 0.3

        [Header(Root Shade)]
        _RootShade ("Root Shade", Range(0, 1)) = 0.6
        _RootShadeHeight ("Root Shade Height (share of clump)", Range(0.01, 1)) = 0.6

        [Header(Distance)]
        _TerrainNormalStart ("Terrain Normal Start (m)", Float) = 5
        _TerrainNormalEnd ("Terrain Normal End (m)", Float) = 18

        [Header(Camera Lean)]
        _CameraLean ("Camera Lean", Range(0, 2)) = 0.5
        _CameraLeanRadius ("Camera Lean Radius (m)", Float) = 2

        [Header(Edge On Fade)]
        _EdgeFadeStart ("Edge Fade Start (facing)", Range(0, 1)) = 0.35
        _EdgeFadeEnd ("Edge Fade End (facing)", Range(0, 1)) = 0.1
    }

    SubShader
    {
        // AlwaysRenderMotionVectors: the indirect draw's own transform never changes, so without it URP would skip the motion vectors pass and the leaning grass would read as still
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "AlwaysRenderMotionVectors"="true" }
        LOD 100

        // Standard's passes, each naming the setup that loads a clump's matrix from _GrassInstances; target 4.5 for the StructuredBuffer read; no Meta pass (not lightmapped)
        HLSLINCLUDE
        #include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassInput.hlsl"
        // the functions GrassInput's hook macros name; they must be compiled before any pass file expands those hooks
        #include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassInstancing.hlsl"
        #include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassDeformation.hlsl"
        #include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassCoverage.hlsl"
        #include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassSurface.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull [_Cull]
            // output alpha picks how many MSAA samples the pixel writes, so blade edges cut from the atlas get one step per sample instead of all-or-nothing
            AlphaToMask On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma instancing_options procedural:SagaGrassSetupInstance
            // coverage instead of a cutoff test; the other passes keep SagaGrassAlphaClip
            #undef SAGA_ALPHA_CLIP
            #define SAGA_ALPHA_CLIP(uv) SagaGrassCoverageClip(uv, IN.positionHCS)
            #define SAGA_OUTPUT_ALPHA(alpha) sagaGrassCoverage
            #include_with_pragmas "Packages/com.saltbox.saga/World/Grass/Shaders/GrassLighting.hlsl"
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardForwardPass.hlsl"
            ENDHLSL
        }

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
            #pragma instancing_options procedural:SagaGrassSetupInstance
            // edge-on is measured against the camera, but the shadow map is drawn from the sun, so the shadow keeps every card
            #undef SAGA_ALPHA_CLIP
            #define SAGA_ALPHA_CLIP(uv) SagaAlphaClip(uv)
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
            #pragma instancing_options procedural:SagaGrassSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardDepthOnlyPass.hlsl"
            ENDHLSL
        }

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
            #pragma instancing_options procedural:SagaGrassSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardDepthNormalsPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }

            ColorMask RG
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex MotionVectorsVert
            #pragma fragment MotionVectorsFrag
            // the setup also writes the previous matrix, so last frame's position is this clump's, not the draw's
            #pragma instancing_options procedural:SagaGrassSetupInstance
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardMotionVectorsPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
