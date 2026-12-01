Shader "Saga/Terrain"
{
    Properties
    {
        [NoScaleOffset] _Layer0BaseMap ("Base Map", 2D) = "white" {}
        _Layer0BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _Layer0NormalMap ("Normal Map", 2D) = "bump" {}
        _Layer0NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _Layer0ORMMap ("ORM", 2D) = "white" {}
        _Layer0Roughness ("Roughness", Range(0, 1)) = 1
        _Layer0Metallic ("Metallic", Range(0, 1)) = 0
        _Layer0OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        [NoScaleOffset] _Layer0HeightMap ("Height Map", 2D) = "grey" {}
        _Layer0MetresPerTile ("Metres Per Tile", Range(0.1, 32)) = 4
        [ToggleUI] _Layer0HexTiling ("Hex Tiling", Float) = 0
        _Layer0HexBlendSharpness ("Hex Blend Sharpness", Range(1, 16)) = 7
        _Layer0HexFeatureBias ("Hex Feature Bias", Range(0, 1)) = 0.6
        [NoScaleOffset] _Layer0MacroMap ("Macro Map", 2D) = "linearGrey" {}
        _Layer0MacroTiling ("Macro Tiling", Range(0.001, 1)) = 0.05
        _Layer0MacroStrength ("Macro Strength", Range(0, 1)) = 0
        [ToggleUI] _Layer0POM ("Parallax Occlusion Mapping", Float) = 0
        _Layer0POMDepth ("POM Depth (m)", Range(0, 0.5)) = 0.05
        _Layer0POMMin ("POM Height Remap Min", Range(0, 1)) = 0
        _Layer0POMMax ("POM Height Remap Max", Range(0, 1)) = 1
        [IntRange] _Layer0POMSteps ("POM Steps (Grazing)", Range(1, 64)) = 16
        [IntRange] _Layer0POMMinSteps ("POM Steps (Head-On)", Range(1, 64)) = 4
        [ToggleUI] _Layer0POMShadow ("POM Self-Shadowing", Float) = 0
        _Layer0POMShadowHardness ("POM Shadow Hardness", Range(1, 50)) = 25

        [NoScaleOffset] _Layer1BaseMap ("Base Map", 2D) = "white" {}
        _Layer1BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _Layer1NormalMap ("Normal Map", 2D) = "bump" {}
        _Layer1NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _Layer1ORMMap ("ORM", 2D) = "white" {}
        _Layer1Roughness ("Roughness", Range(0, 1)) = 1
        _Layer1Metallic ("Metallic", Range(0, 1)) = 0
        _Layer1OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        [NoScaleOffset] _Layer1HeightMap ("Height Map", 2D) = "grey" {}
        _Layer1MetresPerTile ("Metres Per Tile", Range(0.1, 32)) = 4
        [ToggleUI] _Layer1HexTiling ("Hex Tiling", Float) = 0
        _Layer1HexBlendSharpness ("Hex Blend Sharpness", Range(1, 16)) = 7
        _Layer1HexFeatureBias ("Hex Feature Bias", Range(0, 1)) = 0.6
        [NoScaleOffset] _Layer1MacroMap ("Macro Map", 2D) = "linearGrey" {}
        _Layer1MacroTiling ("Macro Tiling", Range(0.001, 1)) = 0.05
        _Layer1MacroStrength ("Macro Strength", Range(0, 1)) = 0
        [ToggleUI] _Layer1POM ("Parallax Occlusion Mapping", Float) = 0
        _Layer1POMDepth ("POM Depth (m)", Range(0, 0.5)) = 0.05
        _Layer1POMMin ("POM Height Remap Min", Range(0, 1)) = 0
        _Layer1POMMax ("POM Height Remap Max", Range(0, 1)) = 1
        [IntRange] _Layer1POMSteps ("POM Steps (Grazing)", Range(1, 64)) = 16
        [IntRange] _Layer1POMMinSteps ("POM Steps (Head-On)", Range(1, 64)) = 4
        [ToggleUI] _Layer1POMShadow ("POM Self-Shadowing", Float) = 0
        _Layer1POMShadowHardness ("POM Shadow Hardness", Range(1, 50)) = 25
        _Layer1StartHeight ("Start Height (m)", Range(-50, 150)) = 0
        _Layer1TransitionWidth ("Transition Width (m)", Range(0.01, 20)) = 1.5
        _Layer1EdgeNoise ("Edge Noise (m)", Range(0, 20)) = 1.5
        _Layer1EdgeNoiseScale ("Edge Noise Scale (m)", Range(0.5, 100)) = 8
        _Layer1HeightBlendStrength ("Height Blend Strength", Range(0, 1)) = 0.5
        _Layer1HeightBlendDepth ("Height Blend Depth", Range(0.01, 0.5)) = 0.1

        [NoScaleOffset] _Layer2BaseMap ("Base Map", 2D) = "white" {}
        _Layer2BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _Layer2NormalMap ("Normal Map", 2D) = "bump" {}
        _Layer2NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _Layer2ORMMap ("ORM", 2D) = "white" {}
        _Layer2Roughness ("Roughness", Range(0, 1)) = 1
        _Layer2Metallic ("Metallic", Range(0, 1)) = 0
        _Layer2OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        [NoScaleOffset] _Layer2HeightMap ("Height Map", 2D) = "grey" {}
        _Layer2MetresPerTile ("Metres Per Tile", Range(0.1, 32)) = 4
        [ToggleUI] _Layer2HexTiling ("Hex Tiling", Float) = 0
        _Layer2HexBlendSharpness ("Hex Blend Sharpness", Range(1, 16)) = 7
        _Layer2HexFeatureBias ("Hex Feature Bias", Range(0, 1)) = 0.6
        [NoScaleOffset] _Layer2MacroMap ("Macro Map", 2D) = "linearGrey" {}
        _Layer2MacroTiling ("Macro Tiling", Range(0.001, 1)) = 0.05
        _Layer2MacroStrength ("Macro Strength", Range(0, 1)) = 0
        [ToggleUI] _Layer2POM ("Parallax Occlusion Mapping", Float) = 0
        _Layer2POMDepth ("POM Depth (m)", Range(0, 0.5)) = 0.05
        _Layer2POMMin ("POM Height Remap Min", Range(0, 1)) = 0
        _Layer2POMMax ("POM Height Remap Max", Range(0, 1)) = 1
        [IntRange] _Layer2POMSteps ("POM Steps (Grazing)", Range(1, 64)) = 16
        [IntRange] _Layer2POMMinSteps ("POM Steps (Head-On)", Range(1, 64)) = 4
        [ToggleUI] _Layer2POMShadow ("POM Self-Shadowing", Float) = 0
        _Layer2POMShadowHardness ("POM Shadow Hardness", Range(1, 50)) = 25
        _Layer2StartHeight ("Start Height (m)", Range(-50, 150)) = 4
        _Layer2TransitionWidth ("Transition Width (m)", Range(0.01, 20)) = 1.5
        _Layer2EdgeNoise ("Edge Noise (m)", Range(0, 20)) = 1.5
        _Layer2EdgeNoiseScale ("Edge Noise Scale (m)", Range(0.5, 100)) = 8
        _Layer2HeightBlendStrength ("Height Blend Strength", Range(0, 1)) = 0.5
        _Layer2HeightBlendDepth ("Height Blend Depth", Range(0.01, 0.5)) = 0.1

        [NoScaleOffset] _Layer3BaseMap ("Base Map", 2D) = "white" {}
        _Layer3BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _Layer3NormalMap ("Normal Map", 2D) = "bump" {}
        _Layer3NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _Layer3ORMMap ("ORM", 2D) = "white" {}
        _Layer3Roughness ("Roughness", Range(0, 1)) = 1
        _Layer3Metallic ("Metallic", Range(0, 1)) = 0
        _Layer3OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        [NoScaleOffset] _Layer3HeightMap ("Height Map", 2D) = "grey" {}
        _Layer3MetresPerTile ("Metres Per Tile", Range(0.1, 32)) = 4
        [ToggleUI] _Layer3HexTiling ("Hex Tiling", Float) = 0
        _Layer3HexBlendSharpness ("Hex Blend Sharpness", Range(1, 16)) = 7
        _Layer3HexFeatureBias ("Hex Feature Bias", Range(0, 1)) = 0.6
        [NoScaleOffset] _Layer3MacroMap ("Macro Map", 2D) = "linearGrey" {}
        _Layer3MacroTiling ("Macro Tiling", Range(0.001, 1)) = 0.05
        _Layer3MacroStrength ("Macro Strength", Range(0, 1)) = 0
        [ToggleUI] _Layer3POM ("Parallax Occlusion Mapping", Float) = 0
        _Layer3POMDepth ("POM Depth (m)", Range(0, 0.5)) = 0.05
        _Layer3POMMin ("POM Height Remap Min", Range(0, 1)) = 0
        _Layer3POMMax ("POM Height Remap Max", Range(0, 1)) = 1
        [IntRange] _Layer3POMSteps ("POM Steps (Grazing)", Range(1, 64)) = 16
        [IntRange] _Layer3POMMinSteps ("POM Steps (Head-On)", Range(1, 64)) = 4
        [ToggleUI] _Layer3POMShadow ("POM Self-Shadowing", Float) = 0
        _Layer3POMShadowHardness ("POM Shadow Hardness", Range(1, 50)) = 25
        _Layer3StartHeight ("Start Height (m)", Range(-50, 150)) = 18
        _Layer3TransitionWidth ("Transition Width (m)", Range(0.01, 20)) = 1.5
        _Layer3EdgeNoise ("Edge Noise (m)", Range(0, 20)) = 1.5
        _Layer3EdgeNoiseScale ("Edge Noise Scale (m)", Range(0.5, 100)) = 8
        _Layer3HeightBlendStrength ("Height Blend Strength", Range(0, 1)) = 0.5
        _Layer3HeightBlendDepth ("Height Blend Depth", Range(0.01, 0.5)) = 0.1

        // paint slots 1 and 2, filled from SagaTerrain's Paint Materials and laid over the bands where the paint map covers them
        [NoScaleOffset] _Layer4BaseMap ("Base Map", 2D) = "white" {}
        _Layer4BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _Layer4NormalMap ("Normal Map", 2D) = "bump" {}
        _Layer4NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _Layer4ORMMap ("ORM", 2D) = "white" {}
        _Layer4Roughness ("Roughness", Range(0, 1)) = 1
        _Layer4Metallic ("Metallic", Range(0, 1)) = 0
        _Layer4OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        [NoScaleOffset] _Layer4HeightMap ("Height Map", 2D) = "grey" {}
        _Layer4MetresPerTile ("Metres Per Tile", Range(0.1, 32)) = 4
        [ToggleUI] _Layer4HexTiling ("Hex Tiling", Float) = 0
        _Layer4HexBlendSharpness ("Hex Blend Sharpness", Range(1, 16)) = 7
        _Layer4HexFeatureBias ("Hex Feature Bias", Range(0, 1)) = 0.6
        [NoScaleOffset] _Layer4MacroMap ("Macro Map", 2D) = "linearGrey" {}
        _Layer4MacroTiling ("Macro Tiling", Range(0.001, 1)) = 0.05
        _Layer4MacroStrength ("Macro Strength", Range(0, 1)) = 0
        _Layer4HeightBlendStrength ("Height Blend Strength", Range(0, 1)) = 0.5
        _Layer4HeightBlendDepth ("Height Blend Depth", Range(0.01, 0.5)) = 0.1
        _Layer4PaintNoise ("Edge Breakup", Range(0, 2)) = 1
        _Layer4PaintNoiseScale ("Edge Breakup Scale (m)", Range(0.05, 4)) = 0.5
        [HideInInspector] _Layer4InUse ("In Use", Float) = 0

        [NoScaleOffset] _Layer5BaseMap ("Base Map", 2D) = "white" {}
        _Layer5BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset][Normal] _Layer5NormalMap ("Normal Map", 2D) = "bump" {}
        _Layer5NormalScale ("Normal Scale", Range(0, 10)) = 1
        [NoScaleOffset] _Layer5ORMMap ("ORM", 2D) = "white" {}
        _Layer5Roughness ("Roughness", Range(0, 1)) = 1
        _Layer5Metallic ("Metallic", Range(0, 1)) = 0
        _Layer5OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        [NoScaleOffset] _Layer5HeightMap ("Height Map", 2D) = "grey" {}
        _Layer5MetresPerTile ("Metres Per Tile", Range(0.1, 32)) = 4
        [ToggleUI] _Layer5HexTiling ("Hex Tiling", Float) = 0
        _Layer5HexBlendSharpness ("Hex Blend Sharpness", Range(1, 16)) = 7
        _Layer5HexFeatureBias ("Hex Feature Bias", Range(0, 1)) = 0.6
        [NoScaleOffset] _Layer5MacroMap ("Macro Map", 2D) = "linearGrey" {}
        _Layer5MacroTiling ("Macro Tiling", Range(0.001, 1)) = 0.05
        _Layer5MacroStrength ("Macro Strength", Range(0, 1)) = 0
        _Layer5HeightBlendStrength ("Height Blend Strength", Range(0, 1)) = 0.5
        _Layer5HeightBlendDepth ("Height Blend Depth", Range(0.01, 0.5)) = 0.1
        _Layer5PaintNoise ("Edge Breakup", Range(0, 2)) = 1
        _Layer5PaintNoiseScale ("Edge Breakup Scale (m)", Range(0.05, 4)) = 0.5
        [HideInInspector] _Layer5InUse ("In Use", Float) = 0

        _POMFadeEnd ("POM Distance (m)", Range(1, 200)) = 40

        // set on the runtime copy by SagaTerrain from how many layer slots are filled
        [HideInInspector] _LayerCount ("Layer Count", Float) = 4

        // keyword-only toggles for Standard's lighting; same names and keywords as Standard, so its pragmas pick them up
        [ToggleOff(_SPECULAR_AA_OFF)] _SpecularAA ("Specular Anti-Aliasing", Float) = 1
        [ToggleOff(_MULTISCATTER_OFF)] _MultiScatter ("Multiple Scattering Compensation", Float) = 1
        [ToggleOff(_ENERGY_BALANCE_OFF)] _EnergyBalance ("Diffuse/Specular Energy Balance", Float) = 1
        [ToggleOff(_SPECULAR_OCCLUSION_OFF)] _SpecularOcclusion ("Specular/Horizon Occlusion", Float) = 1
        [ToggleOff] _EnvironmentReflections ("Environment Reflections", Float) = 1

        // Standard's passes run every uv through TRANSFORM_TEX(uv, _BaseMap); undeclared, its tiling would be zero
        [HideInInspector] _BaseMap ("Base Map", 2D) = "white" {}
        // set on the runtime copy by SagaTerrain; the Meta pass needs the ground's height and placement to render the terrain in uv space
        [HideInInspector] _TerrainHeightmap ("Terrain Heightmap", 2D) = "black" {}
        [HideInInspector] _TerrainBounds ("Terrain Bounds", Vector) = (-500, -500, 1000, 0)
        // set on the runtime copy by SagaTerrain from the data's paint layer; black reads as unpainted everywhere
        [HideInInspector] _TerrainPaintMap ("Terrain Paint Map", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        // Standard's passes, with the layer blend swapped in through SAGA_MODIFY_SURFACE
        HLSLINCLUDE
        #include "Packages/com.saltbox.saga/World/Terrain/Shaders/TerrainInput.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // SagaSampleTerrainSurface must be compiled before Frag, which expands SAGA_MODIFY_SURFACE
            #include "Packages/com.saltbox.saga/World/Terrain/Shaders/TerrainSurface.hlsl"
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardDepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #include_with_pragmas "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardDepthNormalsPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment SagaTerrainFragmentMeta
            #include_with_pragmas "Packages/com.saltbox.saga/World/Terrain/Shaders/TerrainMetaPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "Saga.World.Editor.TerrainShaderGUI"
}
