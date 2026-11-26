#ifndef SAGA_TERRAIN_INPUT_INCLUDED
#define SAGA_TERRAIN_INPUT_INCLUDED

#define SAGA_TERRAIN_LAYER_PROPERTIES(index) \
    float4 _Layer##index##BaseColor; \
    float _Layer##index##NormalScale; \
    float _Layer##index##Roughness; \
    float _Layer##index##Metallic; \
    float _Layer##index##OcclusionStrength; \
    float _Layer##index##MetresPerTile; \
    float _Layer##index##HexTiling; \
    float _Layer##index##HexBlendSharpness; \
    float _Layer##index##HexFeatureBias; \
    float _Layer##index##MacroTiling; \
    float _Layer##index##MacroStrength; \
    float _Layer##index##POM; \
    float _Layer##index##POMDepth; \
    float _Layer##index##POMMin; \
    float _Layer##index##POMMax; \
    float _Layer##index##POMSteps; \
    float _Layer##index##POMMinSteps; \
    float _Layer##index##POMShadow; \
    float _Layer##index##POMShadowHardness;

// the boundary a layer owns is its lower edge, against the layer below; layer 0 has none
#define SAGA_TERRAIN_BOUNDARY_PROPERTIES(index) \
    float _Layer##index##StartHeight; \
    float _Layer##index##TransitionWidth; \
    float _Layer##index##EdgeNoise; \
    float _Layer##index##EdgeNoiseScale; \
    float _Layer##index##HeightBlendStrength; \
    float _Layer##index##HeightBlendDepth;

// appended to Standard's UnityPerMaterial, so every pass sees the same layout and the SRP Batcher keeps the material compatible
#define SAGA_EXTRA_MATERIAL_PROPERTIES \
    SAGA_TERRAIN_LAYER_PROPERTIES(0) \
    SAGA_TERRAIN_LAYER_PROPERTIES(1) \
    SAGA_TERRAIN_LAYER_PROPERTIES(2) \
    SAGA_TERRAIN_LAYER_PROPERTIES(3) \
    SAGA_TERRAIN_BOUNDARY_PROPERTIES(1) \
    SAGA_TERRAIN_BOUNDARY_PROPERTIES(2) \
    SAGA_TERRAIN_BOUNDARY_PROPERTIES(3) \
    float _POMFadeEnd; \
    float _LayerCount; \
    float4 _TerrainBounds; \
    float4 _TerrainHeightmap_TexelSize;

// IN and viewDirWS are Standard's Frag locals, picked up by name; every SagaSurface field is overwritten, so Standard's own sampling compiles away
#define SAGA_MODIFY_SURFACE(surf, positionWS) surf = SagaSampleTerrainSurface(positionWS, normalize(IN.normalWS), viewDirWS)

#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardInput.hlsl"

#define SAGA_TERRAIN_LAYER_TEXTURES(index) \
    TEXTURE2D(_Layer##index##BaseMap); \
    TEXTURE2D(_Layer##index##NormalMap); \
    TEXTURE2D(_Layer##index##ORMMap); \
    TEXTURE2D(_Layer##index##HeightMap); \
    TEXTURE2D(_Layer##index##MacroMap);

SAGA_TERRAIN_LAYER_TEXTURES(0)
SAGA_TERRAIN_LAYER_TEXTURES(1)
SAGA_TERRAIN_LAYER_TEXTURES(2)
SAGA_TERRAIN_LAYER_TEXTURES(3)

// one sampler for all the layer textures; a stage gets 16 samplers and URP's lighting already uses several
SAMPLER(sampler_Layer0BaseMap);

// the composed height in metres, downsampled; only the Meta pass reads it, to know where each band lies when it renders the terrain in uv space
TEXTURE2D(_TerrainHeightmap);
SAMPLER(sampler_TerrainHeightmap);

#endif
