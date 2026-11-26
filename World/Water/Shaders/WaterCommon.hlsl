#ifndef SAGA_WATER_COMMON_INCLUDED
#define SAGA_WATER_COMMON_INCLUDED

// the water's optics shared by the surface and the underwater pass, so looking down from above and looking along from below agree

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Fog.hlsl"

// refractive index of water; sets both the surface reflectance and how far sunlight bends entering it
#define SAGA_WATER_IOR 1.33h
// per-metre absorption of lake water at density 1; the channel ratio is what makes depth turn blue-green
#define SAGA_WATER_ABSORPTION half3(0.45h, 0.09h, 0.06h)
// Henyey-Greenstein g for natural water, whose particles scatter mostly forward (measured 0.8-0.9)
#define SAGA_WATER_SCATTER_ANISOTROPY 0.8

// Henyey-Greenstein: share of scattered light leaving at an angle whose cosine is cosAngle; g > 0 favours continuing forward
float SagaHenyeyGreenstein(float cosAngle, float g)
{
    float gSquared = g * g;
    return (1.0 - gSquared) / (4.0 * PI * pow(max(1.0 + gSquared - 2.0 * g * cosAngle, 1e-4), 1.5));
}

// fraction of a surface's own colour that survives fog at this point: 1 with fog off, toward 0 in thick fog
float SagaWaterFogVisibility(float3 positionWS)
{
    half fogFactor = ComputeFogFactor(TransformWorldToHClip(positionWS).z);
    // MixFog of black geometry in white fog returns exactly the fog's share, honouring every URP fog mode and the fog-off case
    return 1.0 - MixFogColor(half3(0.0h, 0.0h, 0.0h), half3(1.0h, 1.0h, 1.0h), fogFactor).r;
}

// the opaque copy holds each surface already fogged from the camera to it; this recovers the colour it had before
half3 SagaWaterRemoveFog(half3 foggedColor, float3 positionWS)
{
    float visibility = SagaWaterFogVisibility(positionWS);
    // inverts lerp(fogColor, color, visibility); floored so a fully fogged distant bed doesn't divide into noise
    float3 clearColor = (float3(foggedColor) - float3(SagaFogColor(positionWS)) * (1.0 - visibility)) / max(visibility, 0.001);
    return half3(max(clearColor, 0.0));
}

#endif
