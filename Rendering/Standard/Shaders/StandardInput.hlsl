#ifndef SAGA_STANDARD_INPUT_INCLUDED
#define SAGA_STANDARD_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    float4 _BaseColor;

    float _Cutoff;

    float _NormalScale;

    float _Roughness;

    float _Metallic;
    float _OcclusionStrength;

    float4 _DetailAlbedoMap_ST;
    float _DetailAlbedoMapScale;
    float _DetailNormalMapScale;

    float4 _EmissionColor;
    float _EmissiveIntensity;

    float _WorldUV;
    float _MetresPerTile;
    float _TriplanarSharpness;

    float _POM;
    float _POMDepth;
    float _POMSteps;
    float _POMMinSteps;
    float _POMMin;
    float _POMMax;
    float _POMShadowHardness;

    float _HexBlendSharpness;
    float _HexFeatureBias;
    float _MacroTiling;
    float _MacroStrength;

    // a shader built on Standard's passes appends its own per-material values here, so every pass agrees on the layout
#ifdef SAGA_EXTRA_MATERIAL_PROPERTIES
    SAGA_EXTRA_MATERIAL_PROPERTIES
#endif
CBUFFER_END

// a shader built on Standard's passes moves vertices here; every geometry pass calls it so shadows and depth follow
#ifndef SAGA_MODIFY_POSITION_WS
#define SAGA_MODIFY_POSITION_WS(positionWS, IN)
#endif

// the same displacement as it was last frame, for the motion vectors pass; a shader whose displacement changes over time (wind) defines it with last frame's inputs
#ifndef SAGA_MODIFY_PREVIOUS_POSITION_WS
#define SAGA_MODIFY_PREVIOUS_POSITION_WS(positionWS, IN) SAGA_MODIFY_POSITION_WS(positionWS, IN)
#endif

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);

TEXTURE2D(_NormalMap);
SAMPLER(sampler_NormalMap);

TEXTURE2D(_ORMMap);
SAMPLER(sampler_ORMMap);

TEXTURE2D(_DetailMask);
SAMPLER(sampler_DetailMask);

TEXTURE2D(_DetailAlbedoMap);
SAMPLER(sampler_DetailAlbedoMap);

TEXTURE2D(_DetailNormalMap);
SAMPLER(sampler_DetailNormalMap);

TEXTURE2D(_EmissiveMap);
SAMPLER(sampler_EmissiveMap);

TEXTURE2D(_HeightMap);
SAMPLER(sampler_HeightMap);

TEXTURE2D(_MacroMap);

void SagaAlphaClip(float2 uv)
{
#if defined(_ALPHATEST_ON)
    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * half(_BaseColor.a);
    clip(alpha - half(_Cutoff));
#endif
}

// a shader built on Standard's passes swaps what clips here; every pass calls it so depth and shadows cut out the same holes
#ifndef SAGA_ALPHA_CLIP
#define SAGA_ALPHA_CLIP(uv) SagaAlphaClip(uv)
#endif

#endif
