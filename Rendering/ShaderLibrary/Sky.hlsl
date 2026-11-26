#ifndef SAGA_SKY_INCLUDED
#define SAGA_SKY_INCLUDED

// written by SagaTimeOfDay as globals, so they stay outside UnityPerMaterial; colors arrive already linear
float4 _SagaSkyZenithColor;
float4 _SagaSkyHorizonColor;
float4 _SagaSkyGroundColor;
float _SagaSkyHorizonFalloff;
// unit vector pointing from the camera toward the sun
float4 _SagaSunDirection;
float4 _SagaSunGlowColor;
// x = cos(disc radius), y = cos(disc radius + soft edge), z = glow anisotropy
float4 _SagaSunParams;

// view-ray height (about 0.6 degrees) over which the horizon gradient rounds off instead of meeting at a point
#define SAGA_SKY_HORIZON_KNEE 0.01
// view-ray depth below the horizon (about 0.3 degrees) by which the sky has turned fully to the ground color
#define SAGA_SKY_GROUND_BLEND 0.005

// Henyey-Greenstein phase divided by its peak: 1 looking straight at the body, falling off away from it
float SagaForwardScatter(float cosAngle, float anisotropy)
{
    float denominator = 1.0 + anisotropy * anisotropy - 2.0 * anisotropy * cosAngle;
    return pow(1.0 - anisotropy, 3.0) / pow(max(denominator, 1e-5), 1.5);
}

// the sky without its discs; fog uses it too, because a ray that never hits geometry is fog of infinite depth
float3 SagaSkyRadiance(float3 viewDirection)
{
    // mirrored around the horizon, and flat at zero: a power below 1 of |y| rises with infinite slope there and draws the horizon as a hairline
    float softHeight = sqrt(viewDirection.y * viewDirection.y + SAGA_SKY_HORIZON_KNEE * SAGA_SKY_HORIZON_KNEE) - SAGA_SKY_HORIZON_KNEE;
    float zenithBlend = pow(softHeight, _SagaSkyHorizonFalloff);
    float3 color = lerp(_SagaSkyHorizonColor.rgb, _SagaSkyZenithColor.rgb, zenithBlend);
    // below the horizon the sky stands in for the sea past the water mesh; the blend has to finish before the mesh's edge, a fraction of a degree down
    float groundBlend = smoothstep(0.0, SAGA_SKY_GROUND_BLEND, -viewDirection.y);
    color = lerp(color, _SagaSkyGroundColor.rgb, groundBlend);
    // added after the ground because the glow is haze between the camera and the sea
    float sunCos = dot(viewDirection, _SagaSunDirection.xyz);
    return color + _SagaSunGlowColor.rgb * SagaForwardScatter(sunCos, _SagaSunParams.z);
}

#endif
