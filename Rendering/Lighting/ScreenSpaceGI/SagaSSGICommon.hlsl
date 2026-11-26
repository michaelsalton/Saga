#ifndef SAGA_SSGI_COMMON_INCLUDED
#define SAGA_SSGI_COMMON_INCLUDED

// shared by every SSGI compute kernel; a port of HDRP's ScreenSpaceGlobalIllumination chain onto URP inputs
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonLighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Sampling/Sampling.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// compute shaders don't get URP's per-camera globals reliably, so the C# side pushes its own copies
float4x4 _SagaViewProjection;
float4x4 _SagaInverseViewProjection;
float4x4 _SagaPreviousInverseViewProjection;
// width, height, 1/width, 1/height
float4 _SagaScreenSize;
float4 _SagaZBufferParams;
float4 _SagaCameraPosition;

SamplerState sampler_LinearClamp;
SamplerState sampler_PointClamp;

// URP's forward depth-normals prepass writes the world normal straight into xyz; deferred octahedral packing isn't handled
float3 DecodeSagaNormal(float4 encoded)
{
    return normalize(encoded.xyz);
}

// the pixel's world position rebuilt from its depth, sampled at the pixel centre
float3 SagaPositionFromPixel(uint2 pixel, float deviceDepth)
{
    float2 positionNDC = (pixel + 0.5) * _SagaScreenSize.zw;
    return ComputeWorldSpacePosition(positionNDC, deviceDepth, _SagaInverseViewProjection);
}

float3 SagaViewDirection(float3 positionWS)
{
    return normalize(_SagaCameraPosition.xyz - positionWS);
}

// HDRP's PositionInputs are camera-relative, so its "length(positionWS)" is this
float SagaDistanceToCamera(float3 positionWS)
{
    return length(positionWS - _SagaCameraPosition.xyz);
}

// Owen-scrambled Sobol sequence, decorrelated per pixel by Heitz et al.'s ranking and scrambling tiles (HDRP's GetBNDSequenceSample)
Texture2D<float> _SagaOwenScrambledTexture;
Texture2D<float> _SagaScramblingTile;
Texture2D<float> _SagaRankingTile;

float SagaBlueNoiseSample(uint2 pixelCoord, uint sampleIndex, uint sampleDimension)
{
    pixelCoord = pixelCoord & 127;
    sampleIndex = sampleIndex & 255;
    sampleDimension = sampleDimension & 255;

    // the ranking tile permutes which sequence entry each pixel reads, so neighbours never take the same sample at the same frame
    uint rankingIndex = (pixelCoord.x + pixelCoord.y * 128) * 8 + (sampleDimension & 7);
    uint rankedSampleIndex = sampleIndex ^ clamp((uint)(_SagaRankingTile[uint2(rankingIndex & 127, rankingIndex / 128)] * 256.0), 0, 255);

    uint value = clamp((uint)(_SagaOwenScrambledTexture[uint2(sampleDimension, rankedSampleIndex)] * 256.0), 0, 255);

    // the scrambling tile flips bits per pixel, which is what pushes the leftover error into blue noise
    uint scramblingIndex = (pixelCoord.x + pixelCoord.y * 128) * 8 + (sampleDimension & 7);
    float scramblingValue = min(_SagaScramblingTile[uint2(scramblingIndex & 127, scramblingIndex / 128)], 0.999);
    value = value ^ uint(scramblingValue * 256.0);

    // the scrambling value doubles as sub-step jitter so the 1/256 quantisation differs per pixel
    return (scramblingValue + value) / 256.0;
}

// the raw sequence without per-pixel decorrelation, for tables every pixel shares
float SagaLowDiscrepancySample(uint sampleIndex, uint sampleDimension)
{
    return _SagaOwenScrambledTexture[uint2(sampleDimension, sampleIndex & 255)];
}

// world-space distance over which history or filter taps still count as the same surface
#define MAX_REPROJECTION_DISTANCE 0.1
#define MAX_PIXEL_TOLERANCE 4
#define PROJECTION_EPSILON 0.000001

float ComputeMaxReprojectionWorldRadius(float3 positionWS, float3 normalWS, float pixelSpreadAngleTangent, float maxDistance, float pixelTolerance)
{
    float3 viewWS = SagaViewDirection(positionWS);
    // width of one pixel at this distance, for a surface facing the camera
    float parallelPixelFootprint = pixelSpreadAngleTangent * SagaDistanceToCamera(positionWS);
    // a surface seen edge-on stretches that pixel across much more world space
    float realPixelFootprint = parallelPixelFootprint / max(abs(dot(normalWS, viewWS)), PROJECTION_EPSILON);
    return max(maxDistance, realPixelFootprint * pixelTolerance);
}

float ComputeMaxReprojectionWorldRadius(float3 positionWS, float3 normalWS, float pixelSpreadAngleTangent)
{
    return ComputeMaxReprojectionWorldRadius(positionWS, normalWS, pixelSpreadAngleTangent, MAX_REPROJECTION_DISTANCE, MAX_PIXEL_TOLERANCE);
}

#endif
