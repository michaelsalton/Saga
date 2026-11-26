Shader "Saga/Water"
{
    Properties
    {
        _Roughness ("Roughness", Range(0.01, 0.3)) = 0.03

        _AbsorptionDensity ("Absorption Density", Range(0, 10)) = 5
        _ScatterColor ("Scatter Color", Color) = (0.02, 0.08, 0.07, 1)
        // triples the caustic cost: one web per colour channel
        [Toggle(_CAUSTICS_DISPERSION_ON)] _CausticsDispersion ("Caustic Dispersion", Float) = 0
        [ToggleOff(_SCATTER_PHASE_OFF)] _ScatterPhase ("Scatter Phase Function", Float) = 1
        // _OFF keywords so materials saved before the toggle existed keep the feature on
        // opt-in; size and motion follow the ripple settings and the wind
        [Toggle(_CAUSTICS_ON)] _Caustics ("Caustics", Float) = 0
        _CausticsStrength ("Caustics Strength", Range(0, 4)) = 1.5
        [ToggleOff(_REFRACTION_OFF)] _Refraction ("Refraction", Float) = 1
        _RefractionStrength ("Refraction Strength", Range(0, 0.1)) = 0.02
        _RefractionFadeDepth ("Refraction Full Depth (m)", Range(0.01, 3)) = 0.5

        // opt-in: needs a SagaWaterGrid on the water object, since a plain plane has too few vertices to displace
        [Toggle(_GERSTNER_ON)] _Gerstner ("Gerstner Waves", Float) = 0
        _GerstnerWavelength ("Wave Length (m)", Range(1, 60)) = 8
        _GerstnerSteepness ("Wave Steepness", Range(0, 1)) = 0.5

        [ToggleOff(_RIPPLES_OFF)] _Ripples ("Ripples", Float) = 1
        _RippleWavelength ("Ripple Size (m)", Range(0.001, 1)) = 0.5
        _RippleStrength ("Ripple Strength", Range(0, 1)) = 0.5
        _RippleSpeed ("Ripple Speed (m/s)", Range(0, 1)) = 0.5
        // ripples, caustics and foam churn in place instead of drifting with the wind
        [Toggle(_STILL_WATER_ON)] _StillWater ("Still Water", Float) = 0

        // opt-in so existing materials keep their even ripples; the gust field itself comes from the scene's SagaWind
        [Toggle(_WIND_PATCHES_ON)] _WindPatches ("Wind Gusts", Float) = 0
        _WindPatchCalm ("Lull Ripple Strength", Range(0, 1)) = 0.2
        _WindGustScaleMultiplier ("Gust Size Multiplier", Range(1, 20)) = 6

        [ToggleOff(_SSR_OFF)] _SSR ("Screen-Space Reflections", Float) = 1
        _SSRMaxDistance ("SSR Max Distance (m)", Range(1, 500)) = 100
        _SSRThickness ("SSR Thickness (m)", Range(0.05, 10)) = 1

        [ToggleOff(_FOAM_OFF)] _Foam ("Foam", Float) = 1
        _FoamWidth ("Foam Width", Range(0, 0.1)) = 0.05
        _FoamAlbedo ("Foam Albedo", Color) = (0.9, 0.9, 0.9, 1)
        _FoamOpacity ("Foam Opacity", Range(0, 1)) = 0.5

        _ShoreEdgeSoftness ("Shore Edge Softness (m of depth)", Range(0, 0.2)) = 0.03
        _ShoreEdgeNoiseSize ("Shore Edge Wobble Size (m)", Range(0.05, 2)) = 0.3
        _ShoreEdgeNoiseDepth ("Shore Edge Wobble (m of depth)", Range(0, 0.1)) = 0.015

        // opt-in: only reads right once the water object is raised by Swash Height
        [Toggle(_SWASH_ON)] _Swash ("Swash", Float) = 0
        _SwashHeight ("Swash Height (m)", Range(0, 0.5)) = 0.1
        _SwashPeriod ("Swash Period (s)", Range(1, 15)) = 6
        _SwashNoiseSize ("Swash Lobe Size (m)", Range(0.5, 20)) = 5
        _SwashVariation ("Swash Timing Variation", Range(0, 1)) = 0.4

        // URP's meta vertex runs uv0 through TRANSFORM_TEX(uv, _BaseMap); undeclared, its tiling would be zero
        [HideInInspector] _BaseMap ("Base Map", 2D) = "white" {}
    }

    SubShader
    {
        // transparent queue: draws after URP copies the opaque colour and depth this shader reads
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }

        // no DepthOnly/DepthNormals: water in the depth texture would make the bed read as zero metres away
        // no ShadowCaster: a solid shadow would land on the water's own bed
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            // the fragment composites against the opaque copy itself, so there's nothing to blend with
            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex WaterVert
            #pragma fragment WaterFrag
            #include_with_pragmas "Packages/com.saltbox.saga/World/Water/Shaders/WaterForwardPass.hlsl"
            ENDHLSL
        }

        // Surface Cache GI draws every renderer's Meta pass to learn its bounce albedo, and asserts on any material without one
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment SagaWaterFragmentMeta
            #include_with_pragmas "Packages/com.saltbox.saga/World/Water/Shaders/WaterMetaPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "Saga.World.Editor.WaterShaderGUI"
}
