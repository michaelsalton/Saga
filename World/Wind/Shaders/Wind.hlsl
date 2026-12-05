#ifndef SAGA_WIND_INCLUDED
#define SAGA_WIND_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Noise.hlsl"

// set by SagaWind.cs as globals, so outside UnityPerMaterial
float2 _WindDirection;
float _WindStrength;
float _WindGustiness;
float _WindGustScale;
// metres the gust field has scrolled downwind, integrated in C# double so it doesn't lose precision over a long session
float2 _WindGustOffset;
// each layer's phase in cycles, integrated and wrapped separately in C#: x,y main sway, z branch
float4 _WindPhases;
float _WindBranchAmplitude;
// the two above as they were last frame; motion vectors run the wind once with each and write the difference
float2 _WindGustOffsetPrevious;
float4 _WindPhasesPrevious;

// the time-varying part of the wind: everything that moves a vertex from one frame to the next with the settings unchanged
struct SagaWindClock
{
    float2 gustOffset;
    float4 phases;
};

SagaWindClock SagaWindNow()
{
    SagaWindClock clock;
    clock.gustOffset = _WindGustOffset;
    clock.phases = _WindPhases;
    return clock;
}

SagaWindClock SagaWindPrevious()
{
    SagaWindClock clock;
    clock.gustOffset = _WindGustOffsetPrevious;
    clock.phases = _WindPhasesPrevious;
    return clock;
}

// Crysis' stand-in for sin: a triangle wave rounded by a cubic, period 1 cycle, output in [-1, 1]
float SagaSmoothTriangleWave(float cycles)
{
    float triangleWave = abs(frac(cycles + 0.5) * 2.0 - 1.0);
    return triangleWave * triangleWave * (3.0 - 2.0 * triangleWave) * 2.0 - 1.0;
}

// the gust fBm before the contrast stretch, 0..1; split out so the debug view can show it raw
float SagaWindGustNoiseAt(float2 positionXZ, float2 gustOffset)
{
    float2 gustUV = (positionXZ - gustOffset) * rcp(max(_WindGustScale, 0.01));
    return SagaFbm(gustUV, 2, 0.5) * 0.5 + 0.5;
}

// 0 in a lull, 2 in a gust, 1 on average; sampled at the pivot so a gust takes the whole plant at once
float SagaWindGustAt(float3 pivotWS, float2 gustOffset)
{
    float gustNoise = SagaWindGustNoiseAt(pivotWS.xz, gustOffset);
    // fBm clusters tightly around 0.5, so stretch it or every plant would feel nearly the same gust
    float gust01 = smoothstep(0.35, 0.65, gustNoise);
    return lerp(1.0, gust01 * 2.0, _WindGustiness);
}

float SagaWindGust(float3 pivotWS)
{
    return SagaWindGustAt(pivotWS, _WindGustOffset);
}

// the wind at one moment; SagaApplyWind below is this frame, and motion vectors also call it with last frame's clock
float3 SagaApplyWindAt(SagaWindClock clock, float3 positionWS, float3 pivotWS, float bendWeight, float branchWeight)
{
    float gust = SagaWindGustAt(pivotWS, clock.gustOffset);
    float3 downwind = float3(_WindDirection.x, 0, _WindDirection.y);
    float3 crosswind = float3(-_WindDirection.y, 0, _WindDirection.x);
    // random per plant, so neighbours caught in the same gust still don't rock in lockstep
    float plantPhase = SagaHash21(pivotWS.xz);
    float3 fromPivot = positionWS - pivotWS;

    // two waves at a ratio that never lines up, so the sway never visibly repeats
    float mainSway = 0.6 * SagaSmoothTriangleWave(clock.phases.x + plantPhase) + 0.4 * SagaSmoothTriangleWave(clock.phases.y + plantPhase);
    // mostly a steady lean downwind with a rock around it; the gust scales both
    float3 offset = downwind * (_WindStrength * gust * (0.7 + 0.3 * mainSway) * bendWeight);

    // phase drifts about one cycle per metre across the plant, so nearby vertices swing together like one branch
    float branchPhase = clock.phases.z + plantPhase + dot(fromPivot, float3(1.3, 0.7, 1.1));
    offset += crosswind * (SagaSmoothTriangleWave(branchPhase) * _WindBranchAmplitude * gust * branchWeight);

    float3 bentWS = positionWS + offset;

    // put the vertex back at its original distance from the pivot so stems arc instead of stretching
    float stemLength = length(fromPivot);
    float3 pivotToBent = bentWS - pivotWS;
    return pivotWS + pivotToBent * (stemLength * rsqrt(max(dot(pivotToBent, pivotToBent), 1e-6)));
}

float3 SagaApplyWind(float3 positionWS, float3 pivotWS, float bendWeight, float branchWeight)
{
    return SagaApplyWindAt(SagaWindNow(), positionWS, pivotWS, bendWeight, branchWeight);
}
#endif
