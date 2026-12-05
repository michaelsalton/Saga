#ifndef SAGA_GRASS_INPUT_INCLUDED
#define SAGA_GRASS_INPUT_INCLUDED

// both must exist before Standard's input and passes are included, since the macros are expanded inside them
#define SAGA_EXTRA_MATERIAL_PROPERTIES float _GrassClumpHeight; half4 _DryTint; half _DryAmount; float _DryPatchSize; half _BrightnessVariation; half4 _TransmissionTint; half _TransmissionScale; half _TransmissionPower; half _TransmissionDistortion; float _TerrainNormalStart; float _TerrainNormalEnd; float _EdgeFadeStart; float _EdgeFadeEnd; float _CameraLean; float _CameraLeanRadius; half _RootShade; float _RootShadeHeight;
// every Standard pass calls SAGA_ALPHA_CLIP(IN.uv) in a fragment whose input is named IN, so the clip position is read from there; the shadow pass swaps back to the plain clip
#define SAGA_ALPHA_CLIP(uv) SagaGrassAlphaClip(uv, IN.positionHCS)
// field by field: SagaSurface is declared after this file, so a function here can't take the whole struct
#define SAGA_MODIFY_SURFACE(surf, positionWS) surf.albedo = SagaGrassVariation(surf.albedo); surf.normalWS = SagaGrassBlendTerrainNormal(surf.normalWS)
#define SAGA_MODIFY_POSITION_WS(positionWS, IN) positionWS = SagaGrassGroundedLean(_GrassCameraPosition, positionWS, IN.positionOS.y)
// the camera the grass leans away from, as it was last frame
#define SAGA_MODIFY_PREVIOUS_POSITION_WS(positionWS, IN) positionWS = SagaGrassGroundedLean(_GrassCameraPositionPrevious, positionWS, IN.positionOS.y)

#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardInput.hlsl"

// matches SagaGrass.GrassInstance field for field
struct SagaGrassInstance
{
    float3 position;
    float yaw;
    float widthScale;
    float heightScale;
    // heightmap rise over run at the root, for the normal the terrain shades with
    float2 terrainGradient;
};

#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
StructuredBuffer<SagaGrassInstance> _GrassInstances;
#endif

// set per camera by SagaGrass, not the material: every pass, shadows included, must lean the grass away from the same viewer
float3 _GrassCameraPosition;
// the same camera's position last frame; walking parts the grass, and that parting is motion the motion vectors must carry
float3 _GrassCameraPositionPrevious;

// set per camera by SagaGrass from the same terrain the placement compute reads, so every card finds the ground its clump's root was placed on
TEXTURE2D(_GrassHeightmap);
SAMPLER(sampler_GrassHeightmap);
// (1/width, 1/height, width, height)
float4 _GrassHeightmapTexelSize;
// (minX, minZ, size, originY)
float4 _GrassTerrainBounds;

// here beside the heightmap because the vertex lean and the fragment root shade both read it
float SagaGrassGroundHeight(float2 positionXZ)
{
    float2 terrainUV = (positionXZ - _GrassTerrainBounds.xy) / _GrassTerrainBounds.z;
    // texel 0 sits on the terrain's edge, the same remap the placement compute uses, so a card's ground and its clump's root agree
    float2 heightmapUV = (terrainUV * (_GrassHeightmapTexelSize.zw - 1.0) + 0.5) * _GrassHeightmapTexelSize.xy;
    return SAMPLE_TEXTURE2D_LOD(_GrassHeightmap, sampler_GrassHeightmap, heightmapUV, 0).r + _GrassTerrainBounds.w;
}

#endif
