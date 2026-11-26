#ifndef SAGA_WATER_INPUT_INCLUDED
#define SAGA_WATER_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    half _Roughness;
    half _AbsorptionDensity;
    float _GerstnerWavelength;
    float _GerstnerSteepness;
    float _RippleWavelength;
    float _RippleStrength;
    float _RippleSpeed;
    float _WindPatchCalm;
    float _WindGustScaleMultiplier;
    half4 _ScatterColor;
    half _CausticsStrength;
    half _RefractionStrength;
    float _RefractionFadeDepth;
    float _SSRMaxDistance;
    float _SSRThickness;
    half _FoamWidth;
    half4 _FoamAlbedo;
    half _FoamOpacity;
    float _ShoreEdgeSoftness;
    float _ShoreEdgeNoiseSize;
    float _ShoreEdgeNoiseDepth;
    float _SwashHeight;
    float _SwashPeriod;
    float _SwashNoiseSize;
    float _SwashVariation;
    // URP's meta vertex runs uv0 through TRANSFORM_TEX(uv, _BaseMap)
    float4 _BaseMap_ST;
CBUFFER_END

#endif
