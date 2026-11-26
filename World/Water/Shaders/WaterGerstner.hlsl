#ifndef SAGA_WATER_GERSTNER_INCLUDED
#define SAGA_WATER_GERSTNER_INCLUDED

#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterInput.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterRipples.hlsl"

#define SAGA_WATER_GRAVITY 9.81
#define SAGA_GERSTNER_WAVES 4
// how far toward the ring's outer edge the geomorph starts, as a fraction of the ring's half-extent
#define SAGA_WATER_GRID_MORPH_START 0.75

// each wave's length as a fraction of Wave Length; ratios that never divide evenly, so the sum never visibly repeats
static const float SagaGerstnerLengthRatio[SAGA_GERSTNER_WAVES] = { 1.0, 0.62, 0.41, 0.27 };
// each wave's angle off downwind in radians; a wind sea spreads either side of the wind
static const float SagaGerstnerAngle[SAGA_GERSTNER_WAVES] = { 0.0, 0.45, -0.6, 0.9 };
// each wave's share of Wave Steepness; the shares sum to 1, so the total can't pass the fold limit
static const float SagaGerstnerShare[SAGA_GERSTNER_WAVES] = { 0.35, 0.28, 0.22, 0.15 };

// sums the Gerstner waves at an undisplaced grid point; sampleSpacing is metres per sample, and waves under 4 samples long fade out rather than alias
void SagaGerstnerWaves(float2 gridXZ, float sampleSpacing, out float3 displacement, out float3 normal)
{
    displacement = 0.0;
    // the flat plane's own tangents; each wave adds its slope on top
    float3 tangent = float3(1.0, 0.0, 0.0);
    float3 binormal = float3(0.0, 0.0, 1.0);
    float2 windDirection = SagaWaterWindDirection();

    [unroll]
    for (int i = 0; i < SAGA_GERSTNER_WAVES; i++)
    {
        float wavelength = _GerstnerWavelength * SagaGerstnerLengthRatio[i];
        // a wave needs about 4 samples per wavelength to have a shape; below that it only jitters, so fade it between 8 and 4
        float resolvable = saturate(wavelength / (sampleSpacing * 4.0) - 1.0);
        float steepness = _GerstnerSteepness * SagaGerstnerShare[i] * resolvable;

        float2 direction = SagaWaterRotate(windDirection, SagaGerstnerAngle[i]);
        float waveNumber = TWO_PI / wavelength;
        // deep-water dispersion: long waves outrun short ones, so the sum keeps changing shape instead of sliding as one sheet
        float phaseSpeed = sqrt(SAGA_WATER_GRAVITY / waveNumber);
        // orbit radius chosen so steepness 1 is exactly where the crest folds into a cusp
        float amplitude = steepness / waveNumber;
        float phase = waveNumber * (dot(direction, gridXZ) - phaseSpeed * _Time.y);
        float sinPhase;
        float cosPhase;
        sincos(phase, sinPhase, cosPhase);

        // circular orbit: water moves forward at the crest and back in the trough, which pinches crests and widens troughs
        displacement += float3(direction.x * amplitude * cosPhase, amplitude * sinPhase, direction.y * amplitude * cosPhase);
        // derivatives of the displaced position with respect to the undisplaced x and z
        tangent += float3(-direction.x * direction.x * steepness * sinPhase, direction.x * steepness * cosPhase, -direction.x * direction.y * steepness * sinPhase);
        binormal += float3(-direction.x * direction.y * steepness * sinPhase, direction.y * steepness * cosPhase, -direction.y * direction.y * steepness * sinPhase);
    }

    normal = normalize(cross(binormal, tangent));
}

// places a SagaWaterGrid vertex around the rendering camera; ringData = (ring spacing, ring half-extent), returns world xz and the spacing after morphing
float2 SagaWaterGridPosition(float2 localXZ, float2 ringData, float baseSpacing, out float sampleSpacing)
{
    float ringSpacing = ringData.x;
    float ringExtent = ringData.y;

    // CDLOD geomorph: toward the outer edge, odd vertices slide onto their even neighbours so the edge lines up exactly with the next, coarser ring
    float morph = saturate((max(abs(localXZ.x), abs(localXZ.y)) / ringExtent - SAGA_WATER_GRID_MORPH_START) / (1.0 - SAGA_WATER_GRID_MORPH_START));
    // 0 on vertices that also exist in the coarser ring, 1 on the ones in between
    float2 oddness = frac(localXZ / ringSpacing * 0.5) * 2.0;
    localXZ -= oddness * ringSpacing * morph;
    sampleSpacing = ringSpacing * (1.0 + morph);

    // every ring snaps to the same step, so ring borders stay matched; the innermost ring's vertices land on fixed world points and don't swim over the waves
    float snapStep = 2.0 * baseSpacing;
    float2 cameraSnap = floor(_WorldSpaceCameraPos.xz / snapStep) * snapStep;
    return localXZ + cameraSnap;
}

#endif
