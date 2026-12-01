#ifndef SAGA_TERRAIN_META_PASS_INCLUDED
#define SAGA_TERRAIN_META_PASS_INCLUDED

#pragma shader_feature EDITOR_VISUALIZATION

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/PBR.hlsl"
#include "Packages/com.saltbox.saga/World/Terrain/Shaders/TerrainSurface.hlsl"

// past the last mip the sampler clamps to the 1x1 one, which the mip chain built as the texture's average
#define SAGA_TERRAIN_AVERAGE_MIP 16.0

// what GI bounces is the ground's colour averaged over metres, so each layer contributes its average albedo and surface values, not its texels
void SagaTerrainAccumulateAverage(TEXTURE2D_PARAM(baseMap, baseSampler), TEXTURE2D_PARAM(ormMap, ormSampler),
                                  half3 baseColor, half roughness, half metallic, half weight,
                                  inout half3 albedo, inout half roughnessSum, inout half metallicSum)
{
    half3 averageAlbedo = SAMPLE_TEXTURE2D_LOD(baseMap, baseSampler, float2(0.5, 0.5), SAGA_TERRAIN_AVERAGE_MIP).rgb * baseColor;
    half3 averageOrm = SAMPLE_TEXTURE2D_LOD(ormMap, ormSampler, float2(0.5, 0.5), SAGA_TERRAIN_AVERAGE_MIP).rgb;
    albedo += averageAlbedo * weight;
    roughnessSum += saturate(averageOrm.g * roughness) * weight;
    metallicSum += saturate(averageOrm.b * metallic) * weight;
}

#define SAGA_TERRAIN_META_LAYER(index, weight) SagaTerrainAccumulateAverage( \
    TEXTURE2D_ARGS(_Layer##index##BaseMap, sampler_Layer0BaseMap), TEXTURE2D_ARGS(_Layer##index##ORMMap, sampler_Layer0BaseMap), \
    _Layer##index##BaseColor.rgb, _Layer##index##Roughness, _Layer##index##Metallic, weight, albedo, roughness, metallic)

// URP's Surface Cache draws this pass once per material onto a quad spanning uv 0-1 and reads the result at each ray hit's uv0, and the chunks' uv0 runs 0-1 across the whole terrain, so this renders the terrain's albedo as one map
half4 SagaTerrainFragmentMeta(Varyings IN) : SV_TARGET
{
    float2 terrainUV = IN.uv;
    // _TerrainBounds: xy = world XZ of the terrain's minimum corner, z = side length in metres, w = world Y of height 0
    float2 positionXZ = _TerrainBounds.xy + terrainUV * _TerrainBounds.z;
    float worldHeight = SAMPLE_TEXTURE2D_LOD(_TerrainHeightmap, sampler_TerrainHeightmap, SagaTerrainGridUV(terrainUV, _TerrainHeightmap_TexelSize), 0).r + _TerrainBounds.w;

    // the same bands as the forward pass, so the bounce colour changes where the visible ground does
    half coverage1 = SAGA_TERRAIN_COVERAGE(1, SAGA_TERRAIN_SEED_1) * step(1.5, _LayerCount);
    half coverage2 = SAGA_TERRAIN_COVERAGE(2, SAGA_TERRAIN_SEED_2) * step(2.5, _LayerCount);
    half coverage3 = SAGA_TERRAIN_COVERAGE(3, SAGA_TERRAIN_SEED_3) * step(3.5, _LayerCount);
    half4 weights;
    weights.w = coverage3;
    weights.z = coverage2 * (1.0h - coverage3);
    weights.y = coverage1 * (1.0h - coverage2) * (1.0h - coverage3);
    weights.x = (1.0h - coverage1) * (1.0h - coverage2) * (1.0h - coverage3);

    // paint lies over the bands as in the forward pass; mip 0, because this renders in uv space where there are no screen derivatives to pick a mip from
    half2 paint = SAMPLE_TEXTURE2D_LOD(_TerrainPaintMap, sampler_TerrainPaintMap, SagaTerrainGridUV(terrainUV, _TerrainPaintMap_TexelSize), 0).rg * half2(_Layer4InUse, _Layer5InUse);
    half3 paintShares = half3(SagaTerrainPaintShares(paint));
    weights *= paintShares.x;

    // height blending is left out: averaged over a GI texel, rocks poking through sand come to the band mix anyway
    half3 albedo = 0.0h;
    half roughness = 0.0h;
    half metallic = 0.0h;
    SAGA_TERRAIN_META_LAYER(0, weights.x);
    SAGA_TERRAIN_META_LAYER(1, weights.y);
    SAGA_TERRAIN_META_LAYER(2, weights.z);
    SAGA_TERRAIN_META_LAYER(3, weights.w);
    SAGA_TERRAIN_META_LAYER(4, paintShares.y);
    SAGA_TERRAIN_META_LAYER(5, paintShares.z);

    // Standard's Meta conversion: diffuse loses what the specular lobe reflects, and rough specular still scatters some light back as if diffuse
    half3 f0 = lerp(SAGA_DIELECTRIC_F0, albedo, metallic);
    MetaInput metaInput = (MetaInput)0;
    metaInput.Albedo = albedo * (1.0h - SAGA_DIELECTRIC_F0) * (1.0h - metallic) + f0 * roughness * roughness * 0.5h;
    return UniversalFragmentMeta(IN, metaInput);
}

#endif
