#ifndef SAGA_GRASS_SURFACE_INCLUDED
#define SAGA_GRASS_SURFACE_INCLUDED

#include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassInput.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Noise.hlsl"

half3 SagaGrassVariation(half3 albedo)
{
    // the root the setup function wrote; every pixel of a clump reads the same one, so a clump is one colour however the lean bends it
    float3 rootWS = GetObjectToWorldMatrix()._m03_m13_m23;

    float patchNoise = SagaValueNoise(rootWS.xz / max(_DryPatchSize, 0.01)) * 0.5 + 0.5;
    // value noise clusters around 0.5, so stretch it or every patch comes out half dry
    half dryness = half(smoothstep(0.35, 0.65, patchNoise));
    albedo = lerp(albedo, albedo * _DryTint.rgb, dryness * _DryAmount);

    half brightness = 1.0h + half(SagaHash21(rootWS.xz) * 2.0 - 1.0) * _BrightnessVariation;
    return albedo * brightness;
}

// far clumps are too small to show the dome's lit and shaded sides, so they take the ground's normal and light exactly like the terrain they fade into
half3 SagaGrassBlendTerrainNormal(half3 normalWS)
{
#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    SagaGrassInstance instance = _GrassInstances[unity_InstanceID];
    half3 terrainNormal = normalize(half3(-instance.terrainGradient.x, 1.0h, -instance.terrainGradient.y));
    // measured from the root, so a whole clump blends together instead of its near and far blades disagreeing
    float rootDistance = distance(instance.position, _WorldSpaceCameraPos);
    half blend = half(saturate((rootDistance - _TerrainNormalStart) / max(_TerrainNormalEnd - _TerrainNormalStart, 1e-3)));
    return normalize(lerp(normalWS, terrainNormal, blend));
#else
    return normalWS;
#endif
}

#endif
