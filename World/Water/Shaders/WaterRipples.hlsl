#ifndef SAGA_WATER_RIPPLES_INCLUDED
#define SAGA_WATER_RIPPLES_INCLUDED

#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Noise.hlsl"
#include "Packages/com.saltbox.saga/World/Wind/Shaders/Wind.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterInput.hlsl"

#define SAGA_WATER_RIPPLE_OCTAVES 5
// amplitude shrinks faster than wavelength (0.4 vs 0.5), so each finer octave is 80% as steep as the last
#define SAGA_WATER_RIPPLE_GAIN 0.4
// per-axis variance of SagaValueNoiseGradient's slope per unit cell, estimated from the quintic fade and uniform corner heights; tune by eye
#define SAGA_WATER_RIPPLE_SLOPE_VARIANCE 0.95
// the largest octaves, the ones still visible far away, are two wave trains crossing instead of one sliding pattern
#define SAGA_WATER_CROSSING_OCTAVES 2
// each crossing train's angle off downwind, in radians (about 40 degrees)
#define SAGA_WATER_CROSSING_ANGLE 0.7
// golden angle: successive octaves' axes never line up, so no direction looks favoured
#define SAGA_WATER_STILL_OCTAVE_TURN 2.39996

// the remaining octaves' travel angle off downwind, in radians; wind seas spread across roughly +-50 degrees
static const float SagaWaterOctaveSpread[SAGA_WATER_RIPPLE_OCTAVES] = { 0.0, 0.0, 0.87, -0.79, 0.26 };

float2 SagaWaterRotate(float2 direction, float angle)
{
    float sine;
    float cosine;
    sincos(angle, sine, cosine);
    return float2(cosine * direction.x - sine * direction.y, sine * direction.x + cosine * direction.y);
}

// value noise with its analytic gradient: x = value in -1..1, yz = d(value)/d(cell)
float3 SagaValueNoiseGradient(float2 cell)
{
    float2 corner = floor(cell);
    float2 local = cell - corner;
    // quintic fade and its derivative; the fade's zero slope at 0 and 1 keeps the gradient continuous across cells
    float2 fade = local * local * local * (local * (local * 6.0 - 15.0) + 10.0);
    float2 fadeSlope = 30.0 * local * local * (local * (local - 2.0) + 1.0);

    float height00 = SagaHash21(corner);
    float height10 = SagaHash21(corner + float2(1.0, 0.0));
    float height01 = SagaHash21(corner + float2(0.0, 1.0));
    float height11 = SagaHash21(corner + float2(1.0, 1.0));
    // how far the four corners are from lying on one plane; it's what makes the bilinear patch curve
    float twist = height00 - height10 - height01 + height11;

    float value = height00 + (height10 - height00) * fade.x + (height01 - height00) * fade.y + twist * fade.x * fade.y;
    float2 gradient = fadeSlope * float2(height10 - height00 + twist * fade.y, height01 - height00 + twist * fade.x);
    return float3(value * 2.0 - 1.0, gradient * 2.0);
}

// unit downwind direction in world xz from SagaWind; with no SagaWind in the scene the global is zero, so fall back to +x rather than freezing the water
float2 SagaWaterWindDirection()
{
    return dot(_WindDirection, _WindDirection) > 0.25 ? _WindDirection : float2(1.0, 0.0);
}

// world-space slope (dh/dx, dh/dz) of an fbm height field without a texture; also the per-axis slope variance of octaves faded below pixel size
float2 SagaWaterRippleSlope(float2 positionXZ, out float lostSlopeVariance)
{
    // metres per pixel as the geometric mean of the axes: a grazing pixel is a long thin ellipse, and its long axis alone would fade ripples still resolvable across the screen
    float footprint = sqrt(length(ddx(positionXZ)) * length(ddy(positionXZ)));

    float frequency = 1.0 / _RippleWavelength;
    // maps world metres to this octave's noise cells; rotating each octave hides the shared grid axes
    float2x2 worldToCell = float2x2(frequency, 0.0, 0.0, frequency);
    float amplitude = 1.0;
    float amplitudeSum = 0.0;
    float2 slope = 0.0;
    lostSlopeVariance = 0.0;
    float2 windDirection = SagaWaterWindDirection();

    [unroll]
    for (int i = 0; i < SAGA_WATER_RIPPLE_OCTAVES; i++)
    {
        // deep-water waves travel at a speed proportional to sqrt(wavelength), so octaves slide past each other instead of moving as one sheet
        float worldSpeed = _RippleSpeed * rsqrt(_RippleWavelength * frequency);
        float travel = _Time.y * worldSpeed;
        float3 noise;
#if defined(_STILL_WATER_ON)
        // a fixed axis instead of the wind, so a wind change can't make the surface jump
        float2 axis = SagaWaterRotate(float2(1.0, 0.0), SAGA_WATER_STILL_OCTAVE_TURN * i);
        // the same train sent both ways along the axis: the drifts cancel and the octave churns in place
        float3 noiseForward = SagaValueNoiseGradient(mul(worldToCell, positionXZ - axis * travel));
        float3 noiseBackward = SagaValueNoiseGradient(mul(worldToCell, positionXZ + axis * travel) + 53.7);
        noise = (noiseForward + noiseBackward) * 0.70710678;
#else
        if (i < SAGA_WATER_CROSSING_OCTAVES)
        {
            // shifting the lookup upwind moves the pattern downwind; two trains either side of the wind interfere, so crests form and break up instead of sliding by
            float2 directionA = SagaWaterRotate(windDirection, SAGA_WATER_CROSSING_ANGLE);
            float2 directionB = SagaWaterRotate(windDirection, -SAGA_WATER_CROSSING_ANGLE);
            float3 noiseA = SagaValueNoiseGradient(mul(worldToCell, positionXZ - directionA * travel));
            // offset so the second train isn't the first one's pattern moving a different way
            float3 noiseB = SagaValueNoiseGradient(mul(worldToCell, positionXZ - directionB * travel) + 53.7);
            // two independent trains add their variances, so 1/sqrt(2) keeps the octave as steep as a single train
            noise = (noiseA + noiseB) * 0.70710678;
        }
        else
        {
            float2 direction = SagaWaterRotate(windDirection, SagaWaterOctaveSpread[i]);
            noise = SagaValueNoiseGradient(mul(worldToCell, positionXZ - direction * travel));
        }
#endif

        // fades the octave out between 4 and 2 pixels per wavelength, the job mipmaps did for a normal map
        float visibility = saturate(2.0 - 4.0 * footprint * frequency);
        // chain rule back to world space: d/dworld = transpose(worldToCell) * d/dcell
        slope += amplitude * visibility * mul(transpose(worldToCell), noise.yz);
        // Toksvig: the faded share still tilts facets inside the pixel, which shows as a blurred reflection instead of vanishing
        float octaveSlopeScale = amplitude * frequency;
        lostSlopeVariance += (1.0 - visibility * visibility) * octaveSlopeScale * octaveSlopeScale * SAGA_WATER_RIPPLE_SLOPE_VARIANCE;
        amplitudeSum += amplitude;

        worldToCell = mul(SAGA_FBM_ROT, worldToCell) * 2.0;
        frequency *= 2.0;
        amplitude *= SAGA_WATER_RIPPLE_GAIN;
    }

    // height = strength * wavelength * fbm, so the wavelength cancels out of the slope and resizing doesn't change steepness
    float slopeScale = _RippleStrength * _RippleWavelength / amplitudeSum;
    lostSlopeVariance *= slopeScale * slopeScale;
    return slope * slopeScale;
}

// ripple scale from the same gust field that bends the foliage: about 1 in average wind, up to 2 in a gust, floored at Lull in still patches
float SagaWaterWindPatchMask(float2 positionXZ)
{
    // shrinking the offset from the gust field's origin enlarges the patches by the multiplier while they still travel at the foliage's gust speed
    float2 gustPosition = _WindGustOffset + (positionXZ - _WindGustOffset) / _WindGustScaleMultiplier;
    float gust = SagaWindGust(float3(gustPosition.x, 0.0, gustPosition.y));
    // even a lull leaves faint micro-ripples; a true zero would turn the patch into a perfect mirror
    return max(gust, _WindPatchCalm);
}

// tilts baseNormal (straight up for flat water, the wave normal under Gerstner) by the ripple slopes
half3 SagaWaterRippleNormal(float2 positionXZ, float3 baseNormal, out float lostSlopeVariance)
{
    float2 slope = SagaWaterRippleSlope(positionXZ, lostSlopeVariance);
#if defined(_WIND_PATCHES_ON)
    float windMask = SagaWaterWindPatchMask(positionXZ);
    // scaling the slope scales the ripple heights, so calm patches flatten toward a mirror
    slope *= windMask;
    // variance goes with slope squared, so distant gusts stay rougher than the calm between them
    lostSlopeVariance *= windMask * windMask;
#endif
    // surface y = h(x, z) has normal (-dh/dx, 1, -dh/dz); adding the ripple's tilt to a non-flat base is exact on flat water and close enough on wave faces at ripple strengths
    return half3(normalize(baseNormal + float3(-slope.x, 0.0, -slope.y)));
}

#endif
