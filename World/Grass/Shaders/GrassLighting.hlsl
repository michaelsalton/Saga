#ifndef SAGA_GRASS_LIGHTING_INCLUDED
#define SAGA_GRASS_LIGHTING_INCLUDED

// ForwardLit only, ahead of StandardForwardPass: SAGA_LIGHTING expands inside its Frag, so the function must already exist when that file is read
// same order StandardForwardPass uses, since Lighting.hlsl reads the probe-volume keywords; included with pragmas, because its include guard would hide the multi_compile from the forward pass's own include
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardLighting.hlsl"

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
