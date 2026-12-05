#ifndef SAGA_GRASS_LIGHTING_INCLUDED
#define SAGA_GRASS_LIGHTING_INCLUDED

// ForwardLit only, ahead of StandardForwardPass: SAGA_LIGHTING expands inside its Frag, so the function must already exist when that file is read
// same order StandardForwardPass uses, since Lighting.hlsl reads the probe-volume keywords; included with pragmas, because its include guard would hide the multi_compile from the forward pass's own include
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardLighting.hlsl"
// for SagaSurface; its include guard turns StandardForwardPass's own include of it into a no-op
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardSurface.hlsl"

// the base map alone: the clump's dome normals already shape the light, a blade a few pixels wide can't show a normal map's relief, and roughness and occlusion are flat across a card
SagaSurface SagaGrassSampleSurface(float2 uv, float3 positionWS, half3 normalWS, half4 tangentWS, half3 viewDirWS, half faceSign)
{
    SagaSurface surface;
    // the same call and arguments as the coverage test's alpha read, so the compiler can share one fetch between them
    half4 baseMap = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
    surface.albedo = baseMap.rgb * _BaseColor.rgb;
    surface.alpha = baseMap.a * _BaseColor.a;
    // interpolation shortens unit normals
    surface.normalWS = normalize(normalWS);
    surface.roughness = saturate(half(_Roughness));
    surface.metallic = 0.0h;
    // the root shade darkens the clump's base instead, on all light rather than indirect only
    surface.ao = 1.0h;
    surface.emissive = 0.0h;
    surface.parallaxShadow = 1.0h;
    return surface;
}

#define SAGA_SAMPLE_SURFACE SagaGrassSampleSurface

// light reaching a blade's lower part has come through the blades above it, so a clump darkens toward its roots; 1 above the shaded band, 1 - Root Shade at the ground
half SagaGrassRootShade(float3 positionWS)
{
    // from the ground under this pixel, not the clump root: every vertex was moved to its own ground height, so on a slope the root's height is off by the slope times the distance from it
    float heightAboveGround = positionWS.y - SagaGrassGroundHeight(positionWS.xz);
    // the setup function's height scale, so a squashed or stretched clump shades over its own height
    float clumpHeightWS = _GrassClumpHeight * GetObjectToWorldMatrix()._m11;
    float height01 = heightAboveGround * rcp(max(clumpHeightWS * _RootShadeHeight, 1e-4));
    return lerp(1.0h - _RootShade, 1.0h, half(smoothstep(0.0, 1.0, saturate(height01))));
}

// Barre-Brisebois & Bouchard, GDC 2011: light that crossed the blade leaves along the sun's travel direction, so it peaks when the sun sits behind the clump in line with the eye
half3 SagaGrassTransmission(half3 N, half3 V, Light light, half3 albedo)
{
    // pulled toward the normal so the glow follows the clump's dome instead of lighting every pixel the same
    half3 transmittedDirection = normalize(light.direction + N * _TransmissionDistortion);
    half forwardScatter = pow(saturate(dot(V, -transmittedDirection)), _TransmissionPower) * _TransmissionScale;
    // light leaving the far side has crossed the pigment, so it comes out more saturated than the reflected colour
    half3 transmittedColor = albedo * _TransmissionTint.rgb;
    // the shadow term is what keeps grass standing in other grass's shadow from glowing
    return transmittedColor * light.color * (light.distanceAttenuation * light.shadowAttenuation * forwardScatter);
}

half3 SagaGrassLighting(InputData inputData, half3 geometricNormalWS, half3 albedo, half metallic, half perceptualRoughness, half ao, half parallaxShadow)
{
    half3 col = SagaStandardLighting(inputData, geometricNormalWS, albedo, metallic, perceptualRoughness, ao, parallaxShadow);
    // a second fetch of the same shadow sample Standard just took; the compiler should merge them, unverified
    Light main = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
    // counted as direct diffuse, so the debug view's direct-diffuse mode shows it and the others hide it
    col += SagaGrassTransmission(inputData.normalWS, inputData.viewDirectionWS, main, albedo) * SagaLightingTermMask().x;
    // on the whole result: the blades above block sun, sky and the light passing through alike, whereas Standard's ao reaches indirect light only
    return col * SagaGrassRootShade(inputData.positionWS);
}

#define SAGA_LIGHTING SagaGrassLighting

#endif
