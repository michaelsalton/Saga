#ifndef SAGA_GRASS_COVERAGE_INCLUDED
#define SAGA_GRASS_COVERAGE_INCLUDED

#include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassInput.hlsl"

// written at the top of the forward fragment and read back as its output alpha; Standard's Frag has no variable that carries it between the two
static half sagaGrassCoverage = 1.0h;

// a card seen edge-on is a thin line that gives the clump away, so it dissolves before it gets there and the cards facing the camera fill in; 1 face-on, 0 edge-on
half SagaGrassFacingVisibility(float4 positionHCS)
{
    // rebuilt from the pixel's screen position and depth, which every pass has, instead of a world position only the forward pass carries
    float3 positionWS = ComputeWorldSpacePosition(GetNormalizedScreenSpaceUV(positionHCS), positionHCS.z, UNITY_MATRIX_I_VP);
    // the drawn triangle's flat normal, so it follows the card as the lean bends it; either face can be the one seen, so its sign doesn't matter
    float3 faceNormal = normalize(cross(ddy(positionWS), ddx(positionWS)));
    // the cosine between the card's normal and the line of sight
    float facing = abs(dot(faceNormal, normalize(_WorldSpaceCameraPos - positionWS)));
    return half(saturate((facing - _EdgeFadeEnd) / max(_EdgeFadeStart - _EdgeFadeEnd, 1e-3)));
}

// share of the pixel's MSAA samples the blade should cover (Golus, "Anti-aliased Alpha Test: The Esoteric Alpha To Coverage")
half SagaGrassCoverage(float2 uv, float4 positionHCS)
{
#if defined(_ALPHATEST_ON)
    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * half(_BaseColor.a);
    // fwidth is how far alpha moves to the next pixel: up close a blade edge ramps over many pixels and far away under one, so dividing by it makes every edge one pixel wide with the cutoff at its middle
    half coverage = saturate((alpha - half(_Cutoff)) / max(fwidth(alpha), 1e-4h) + 0.5h);
    // after the sharpening, which would otherwise turn the dissolve back into a hard edge sweeping across the card
    return coverage * SagaGrassFacingVisibility(positionHCS);
#else
    return 1.0h;
#endif
}

// forward pass: the coverage leaves as output alpha for AlphaToMask; pixels no sample would keep are discarded so a quad with nothing to draw stops before lighting
void SagaGrassCoverageClip(float2 uv, float4 positionHCS)
{
    sagaGrassCoverage = SagaGrassCoverage(uv, positionHCS);
    clip(sagaGrassCoverage - 1e-3h);
}

// passes with one sample per pixel (depth texture, motion vectors) keep what the colour pass covers at least half of, so their edges sit on the drawn blade's
void SagaGrassAlphaClip(float2 uv, float4 positionHCS)
{
#if defined(_ALPHATEST_ON)
    clip(SagaGrassCoverage(uv, positionHCS) - 0.5h);
#endif
}

#endif
