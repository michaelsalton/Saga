#ifndef SAGA_TERRAIN_SURFACE_INCLUDED
#define SAGA_TERRAIN_SURFACE_INCLUDED

#include "Packages/com.saltbox.saga/World/Terrain/Shaders/TerrainInput.hlsl"
// for SagaSurface, which the forward pass's SAGA_MODIFY_SURFACE hook expects back
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardSurface.hlsl"
// cell lookup and patch sampling are shared with Standard; the weights are terrain's own because each layer has its own sharpness and bias
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardHexTiling.hlsl"
// the band coverage, shared with grass placement so grass grows exactly where the grass layer is drawn
#include "Packages/com.saltbox.saga/World/Terrain/Shaders/TerrainBands.hlsl"

struct SagaTerrainLayer
{
    half3 albedo;
    half3 normalTS;
    half roughness;
    half metallic;
    half ao;
};

// how much of the pixel the upper layer takes at one boundary, after height blending: each side's claim is its band share lifted by its height, so where they meet the taller texel wins and sand settles between rocks instead of crossfading over them
half SagaTerrainHeightBlend(half coverage, half lowerHeight, half upperHeight, half strength, half depth)
{
    // outside the transition the band decides alone, so a tall texel can't pop up where its layer was never placed, or punch through where it fully covers
    if (coverage <= 1e-4h)
        return 0.0h;
    if (coverage >= 1.0h - 1e-4h)
        return 1.0h;

    half lowerScore = (1.0h - coverage) + lowerHeight * strength;
    half upperScore = coverage + upperHeight * strength;
    // only claims within the blend depth of the stronger one survive; a shallow depth gives crisp edges around each rock, a deep one a soft mix
    half cutoff = max(lowerScore, upperScore) - max(depth, 1e-3h);
    half lowerShare = max(lowerScore - cutoff, 0.0h);
    half upperShare = max(upperScore - cutoff, 0.0h);
    return upperShare / (lowerShare + upperShare);
}

#define SAGA_TERRAIN_COVERAGE(index, seedOffset) SagaTerrainCoverage(worldHeight, positionXZ, \
    _Layer##index##StartHeight, _Layer##index##TransitionWidth, _Layer##index##EdgeNoise, _Layer##index##EdgeNoiseScale, seedOffset)

// where one layer samples its textures; built once per layer and shared by its height fetch and its surface fetch, so both read the same hex patches
struct SagaTerrainLayerUV
{
    float2 uv;
    float2 uvDdx;
    float2 uvDdy;
    bool hexTiling;
    SagaHexCells hex;
};

SagaTerrainLayerUV SagaTerrainLayerUVAt(float2 positionXZ, float2 positionDdx, float2 positionDdy, float metresPerTile, float hexTiling)
{
    float tilesPerMetre = rcp(max(metresPerTile, 1e-3));
    SagaTerrainLayerUV layerUV;
    layerUV.uv = positionXZ * tilesPerMetre;
    layerUV.uvDdx = positionDdx * tilesPerMetre;
    layerUV.uvDdy = positionDdy * tilesPerMetre;
    layerUV.hexTiling = hexTiling > 0.5;
    // the cells are only arithmetic; the weights are the raw barycentrics until the height fetch sharpens them
    layerUV.hex = SagaHexCellsAt(layerUV.uv);
    return layerUV;
}

// Standard's SagaHexWeights reads its material-wide sharpness and bias; each terrain layer brings its own
float3 SagaTerrainHexWeights(float3 barycentric, float3 feature, float sharpness, float featureBias)
{
    float3 bias = lerp(1.0, feature, featureBias);
    // max: float error leaves tiny negatives near edges, and pow of a negative is NaN
    float3 weights = bias * pow(max(barycentric, 0.0), sharpness);
    return weights * rcp(max(dot(weights, 1.0), 1e-5));
}

half4 SagaSampleTerrainTexture(TEXTURE2D_PARAM(tex, samplerState), SagaTerrainLayerUV layerUV)
{
    // uniform across the draw, so every pixel takes the same side and the branch costs nothing
    [branch] if (layerUV.hexTiling)
        return SagaHexSample(TEXTURE2D_ARGS(tex, samplerState), layerUV.hex, layerUV.uv, layerUV.uvDdx, layerUV.uvDdy);
    return SAMPLE_TEXTURE2D_GRAD(tex, samplerState, layerUV.uv, layerUV.uvDdx, layerUV.uvDdy);
}

// under hex tiling the three patches' heights also decide the patch blend, the same way Standard uses height under POM, so the taller patch shows instead of all three averaging flat
half SagaSampleTerrainHeight(TEXTURE2D_PARAM(heightMap, samplerState), inout SagaTerrainLayerUV layerUV, float hexSharpness, float hexFeatureBias)
{
    [branch] if (layerUV.hexTiling)
    {
        float3 patchHeights = float3(
            SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv + layerUV.hex.offsetA, layerUV.uvDdx, layerUV.uvDdy).r,
            SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv + layerUV.hex.offsetB, layerUV.uvDdx, layerUV.uvDdy).r,
            SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv + layerUV.hex.offsetC, layerUV.uvDdx, layerUV.uvDdy).r);
        layerUV.hex.weights = SagaTerrainHexWeights(layerUV.hex.weights, patchHeights, hexSharpness, hexFeatureBias);
        return half(dot(patchHeights, layerUV.hex.weights));
    }
    return SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv, layerUV.uvDdx, layerUV.uvDdy).r;
}

SagaTerrainLayer SagaSampleTerrainLayer(
    TEXTURE2D_PARAM(baseMap, baseSampler),
    TEXTURE2D_PARAM(normalMap, normalSampler),
    TEXTURE2D_PARAM(ormMap, ormSampler),
    TEXTURE2D_PARAM(macroMap, macroSampler),
    SagaTerrainLayerUV layerUV,
    half3 baseColor, half normalScale, half roughness, half metallic, half occlusionStrength,
    float macroTiling, half macroStrength)
{
    SagaTerrainLayer layer;
    layer.albedo = SagaSampleTerrainTexture(TEXTURE2D_ARGS(baseMap, baseSampler), layerUV).rgb * baseColor;
    // under hex tiling the packed texels are blended before unpacking, as Standard does; with sharpened weights the zones where z is rebuilt from a shortened xy are thin
    layer.normalTS = UnpackNormalScale(SagaSampleTerrainTexture(TEXTURE2D_ARGS(normalMap, normalSampler), layerUV), normalScale);

    // same ORM convention as Standard: roughness and metallic scale the map, occlusion strength fades the map toward no occlusion
    half3 orm = SagaSampleTerrainTexture(TEXTURE2D_ARGS(ormMap, ormSampler), layerUV).rgb;
    layer.ao = saturate(lerp(1.0h, orm.r, occlusionStrength));
    layer.roughness = saturate(orm.g * roughness);
    layer.metallic = saturate(orm.b * metallic);

    // macro variation as in Standard: one large-scale value darkens or lightens whole regions, so the repeat stops lining up at a distance; 0.5 leaves albedo unchanged
    [branch] if (macroStrength > 0.0h)
    {
        half macroValue = SAMPLE_TEXTURE2D_GRAD(macroMap, macroSampler, layerUV.uv * macroTiling, layerUV.uvDdx * macroTiling, layerUV.uvDdy * macroTiling).r;
        layer.albedo *= lerp(1.0h, 2.0h * macroValue, macroStrength);
    }
    return layer;
}

// one layer's height for the parallax march, remapped by its POM min/max like Standard; hex cells are re-found at every step so the march walks one fixed height field
float SagaTerrainParallaxLayerHeight(TEXTURE2D_PARAM(heightMap, samplerState), float2 positionXZ, float2 positionDdx, float2 positionDdy,
                                     float metresPerTile, float hexTiling, float hexSharpness, float hexFeatureBias, float remapMin, float remapMax)
{
    SagaTerrainLayerUV layerUV = SagaTerrainLayerUVAt(positionXZ, positionDdx, positionDdy, metresPerTile, hexTiling);
    float remapScale = rcp(max(remapMax - remapMin, 1e-4));
    [branch] if (layerUV.hexTiling)
    {
        float3 patchHeights = float3(
            SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv + layerUV.hex.offsetA, layerUV.uvDdx, layerUV.uvDdy).r,
            SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv + layerUV.hex.offsetB, layerUV.uvDdx, layerUV.uvDdy).r,
            SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv + layerUV.hex.offsetC, layerUV.uvDdx, layerUV.uvDdy).r);
        patchHeights = saturate((patchHeights - remapMin) * remapScale);
        return dot(patchHeights, SagaTerrainHexWeights(layerUV.hex.weights, patchHeights, hexSharpness, hexFeatureBias));
    }
    float raw = SAMPLE_TEXTURE2D_GRAD(heightMap, samplerState, layerUV.uv, layerUV.uvDdx, layerUV.uvDdy).r;
    return saturate((raw - remapMin) * remapScale);
}

#define SAGA_TERRAIN_PARALLAX_ADD(index, component) \
    [branch] if (weights.component > 0.0h && _Layer##index##POM > 0.5) \
    { \
        height += weights.component * SagaTerrainParallaxLayerHeight(TEXTURE2D_ARGS(_Layer##index##HeightMap, sampler_Layer0BaseMap), \
            positionXZ, positionDdx, positionDdy, _Layer##index##MetresPerTile, _Layer##index##HexTiling, \
            _Layer##index##HexBlendSharpness, _Layer##index##HexFeatureBias, _Layer##index##POMMin, _Layer##index##POMMax); \
        parallaxWeight += weights.component; \
    }

// the surface the ray marches against: the POM layers' heights, averaged by their band shares and renormalised so the field always spans the full 0-1 slab; how much relief a pixel gets is left entirely to the march depth, which already fades with the POM layers' share, so a partly covered pixel loses relief in proportion and not twice over
float SagaTerrainParallaxHeight(float2 positionXZ, float2 positionDdx, float2 positionDdy, half4 weights)
{
    float height = 0.0;
    float parallaxWeight = 0.0;
    SAGA_TERRAIN_PARALLAX_ADD(0, x)
    SAGA_TERRAIN_PARALLAX_ADD(1, y)
    SAGA_TERRAIN_PARALLAX_ADD(2, z)
    SAGA_TERRAIN_PARALLAX_ADD(3, w)
    // the march only runs where some POM layer has a share, so the guard is for float safety, not a real case
    return parallaxWeight > 1e-4 ? height / parallaxWeight : 1.0;
}

// metres of ground one screen pixel spans here; the larger axis, so a foreshortened slope isn't under-measured along its long side
float SagaTerrainMetresPerPixel(float2 positionDdx, float2 positionDdy)
{
    return max(max(length(positionDdx), length(positionDdy)), 1e-5);
}

// how far along the ground a ray travels while it crosses the full depth; the 0.15 floor stops grazing rays shearing off to infinity
float2 SagaTerrainShearXZ(float3 directionTS, float depth, half3 tangentWS, half3 bitangentWS)
{
    float2 shearTS = directionTS.xy * rcp(max(directionTS.z, 0.15)) * depth;
    // tangent and bitangent lie along world X and Z tilted by the slope, so their XZ parts turn the tangent-space shear into a ground offset
    return tangentWS.xz * shearTS.x + bitangentWS.xz * shearTS.y;
}

// 1 where the full relief shifts the image by 1.5 pixels or more, falling to 0 at half a pixel; below that parallax can't move anything visibly, so scaling the depth by this lets those pixels skip the march, and the ramp keeps the relief and its self-shadow from switching off along a line
float SagaTerrainReliefFade(float depth, half3 viewDirWS, half3 tangentWS, half3 bitangentWS, half3 normalWS, float2 positionDdx, float2 positionDdy)
{
    float3 viewTS = float3(dot(viewDirWS, tangentWS), dot(viewDirWS, bitangentWS), dot(viewDirWS, normalWS));
    float2 shearXZ = SagaTerrainShearXZ(viewTS, depth, tangentWS, bitangentWS);
    float pixelsCrossed = length(shearXZ) / SagaTerrainMetresPerPixel(positionDdx, positionDdy);
    return saturate(pixelsCrossed - 0.5);
}

// the angle-based count is a ceiling; once steps are closer together than a pixel, neighbours land in the same pixel and add nothing, so a ray crossing two pixels on screen takes two steps however grazing it is
int SagaTerrainMarchSteps(float2 marchXZ, float2 positionDdx, float2 positionDdy, float grazingSteps, float headOnSteps, float facing)
{
    float pixelsCrossed = length(marchXZ) / SagaTerrainMetresPerPixel(positionDdx, positionDdy);
    int angleSteps = max((int)round(lerp(grazingSteps, headOnSteps, facing)), 1);
    return clamp((int)ceil(pixelsCrossed), 1, angleSteps);
}

// Standard's march (StandardPOM.hlsl), walked in world metres along the ground instead of in one texture's uv, because every layer tiles at its own scale
float2 SagaTerrainParallax(float2 positionXZ, float2 positionDdx, float2 positionDdy, half4 weights, float depth,
                           float grazingSteps, float headOnSteps,
                           half3 viewDirWS, half3 tangentWS, half3 bitangentWS, half3 normalWS, out float hitHeight)
{
    hitHeight = 1.0;
    float3 viewTS = float3(dot(viewDirWS, tangentWS), dot(viewDirWS, bitangentWS), dot(viewDirWS, normalWS));
    // view leaves the surface instead of entering it; marching would offset the wrong way
    [branch] if (viewTS.z <= 0.0)
        return positionXZ;

    float2 shearXZ = SagaTerrainShearXZ(viewTS, depth, tangentWS, bitangentWS);

    // grazing rays cover more ground, so they get more steps, up to one per pixel the ray crosses on screen
    int steps = SagaTerrainMarchSteps(shearXZ, positionDdx, positionDdy, grazingSteps, headOnSteps, viewTS.z);
    float stepHeight = rcp((float)steps);
    float2 stepXZ = shearXZ * stepHeight;

    float rayHeight = 1.0;
    float2 currentXZ = positionXZ;
    float currentHeight = SagaTerrainParallaxHeight(currentXZ, positionDdx, positionDdy, weights);
    float previousRayHeight = rayHeight;
    float2 previousXZ = currentXZ;
    float previousHeight = currentHeight;

    [loop]
    for (int i = 0; i < steps && currentHeight < rayHeight; i++)
    {
        previousRayHeight = rayHeight;
        previousXZ = currentXZ;
        previousHeight = currentHeight;

        rayHeight -= stepHeight;
        currentXZ -= stepXZ;
        currentHeight = SagaTerrainParallaxHeight(currentXZ, positionDdx, positionDdy, weights);
    }

    // the ray crossed the surface between the last two steps; intersecting the two straight segments places the hit between them instead of snapping to a step, which is what keeps the relief from looking terraced
    float above = previousRayHeight - previousHeight;
    float below = currentHeight - rayHeight;
    float hitFraction = saturate(above * rcp(max(above + below, 1e-5)));
    // the shadow march starts here; starting at the top surface instead would leave nothing above it to occlude
    hitHeight = lerp(previousRayHeight, rayHeight, hitFraction);
    return lerp(previousXZ, currentXZ, hitFraction);
}

// Standard's self-shadow march (StandardPOM.hlsl) in world metres: from the hit, climb toward the main light through the same combined surface the view ray walked, and darken by how far the surface rises above the climbing ray; 1 = lit
half SagaTerrainParallaxShadow(float2 hitXZ, float hitHeight, float2 positionDdx, float2 positionDdy, half4 weights, float depth,
                               float grazingSteps, float headOnSteps, float hardness,
                               half3 lightDirWS, half3 tangentWS, half3 bitangentWS, half3 normalWS)
{
    float3 lightTS = float3(dot(lightDirWS, tangentWS), dot(lightDirWS, bitangentWS), dot(lightDirWS, normalWS));
    // light below the surface plane: NdotL already darkens it, and the shear would blow up
    [branch] if (lightTS.z <= 0.0 || hitHeight >= 1.0)
        return 1.0h;

    // climbing toward the light moves along +L, the reverse of the view march's descent along -V
    float2 shearXZ = SagaTerrainShearXZ(lightTS, depth, tangentWS, bitangentWS);
    // the climb only crosses the slab above the hit, so that part of the shear is what spans pixels on screen
    int steps = SagaTerrainMarchSteps(shearXZ * (1.0 - hitHeight), positionDdx, positionDdy, grazingSteps, headOnSteps, lightTS.z);
    // only the slab above the hit can occlude, so the steps cover that and not the full depth
    float stepHeight = (1.0 - hitHeight) * rcp((float)steps);
    float2 stepXZ = shearXZ * stepHeight;

    float rayHeight = hitHeight;
    float2 sampleXZ = hitXZ;
    float occlusion = 0.0;

    [loop]
    for (int i = 1; i <= steps; i++)
    {
        rayHeight += stepHeight;
        sampleXZ += stepXZ;
        float sampleHeight = SagaTerrainParallaxHeight(sampleXZ, positionDdx, positionDdy, weights);
        // near occluders give hard edges and far ones soft, faking the penumbra widening with distance
        occlusion = max(occlusion, (sampleHeight - rayHeight) * (1.0 - (float)i / steps));
        // already fully dark; further samples can't make it lit again
        if (occlusion * hardness >= 1.0)
            break;
    }
    return half(1.0 - saturate(occlusion * hardness));
}

void SagaAccumulateTerrainLayer(SagaTerrainLayer layer, half weight, inout SagaTerrainLayer sum)
{
    sum.albedo += layer.albedo * weight;
    sum.normalTS += layer.normalTS * weight;
    sum.roughness += layer.roughness * weight;
    sum.metallic += layer.metallic * weight;
    sum.ao += layer.ao * weight;
}

#define SAGA_TERRAIN_UV(index, sampleXZ) SagaTerrainLayerUVAt(sampleXZ, positionDdx, positionDdy, \
    _Layer##index##MetresPerTile, _Layer##index##HexTiling)

#define SAGA_TERRAIN_HEIGHT(index, layerUV) SagaSampleTerrainHeight( \
    TEXTURE2D_ARGS(_Layer##index##HeightMap, sampler_Layer0BaseMap), layerUV, \
    _Layer##index##HexBlendSharpness, _Layer##index##HexFeatureBias)

#define SAGA_TERRAIN_LAYER(index, layerUV) SagaSampleTerrainLayer( \
    TEXTURE2D_ARGS(_Layer##index##BaseMap, sampler_Layer0BaseMap), \
    TEXTURE2D_ARGS(_Layer##index##NormalMap, sampler_Layer0BaseMap), \
    TEXTURE2D_ARGS(_Layer##index##ORMMap, sampler_Layer0BaseMap), \
    TEXTURE2D_ARGS(_Layer##index##MacroMap, sampler_Layer0BaseMap), \
    layerUV, _Layer##index##BaseColor.rgb, _Layer##index##NormalScale, \
    _Layer##index##Roughness, _Layer##index##Metallic, _Layer##index##OcclusionStrength, \
    _Layer##index##MacroTiling, _Layer##index##MacroStrength)

// each paint slot's brushed amount here, x = slot 1, y = slot 2; a slot without a material reads 0, since painting it would show the placeholder white
half2 SagaTerrainSamplePaint(float2 positionXZ)
{
    float2 terrainUV = (positionXZ - _TerrainBounds.xy) / _TerrainBounds.z;
    // implicit derivatives pick the mip, so a thin painted path far away averages into the ground around it instead of shimmering; callers keep this outside branches
    half2 paint = SAMPLE_TEXTURE2D(_TerrainPaintMap, sampler_TerrainPaintMap, SagaTerrainGridUV(terrainUV, _TerrainPaintMap_TexelSize)).rg;
    return paint * half2(_Layer4InUse, _Layer5InUse);
}

// set as globals by SagaGrass, so they live outside UnityPerMaterial; unset, the tint's alpha is 0 and the terrain draws untouched
half4 _GrassGroundTint;
float4 _GrassGroundLayerDensity;
float2 _GrassGroundPaintDensity;
// cosines of the slopes where grass starts thinning (x) and where it's gone (y)
float2 _GrassGroundSlopeCos;

// the ground under grass sits in the blades' shade, and ground past the grass window has to carry the field's colour on its own, so the share SagaGrass grows grass on moves toward the tint
half3 SagaTerrainGrassGround(half3 albedo, half4 weights, float3 paintShares, half cosSlope)
{
    [branch] if (_GrassGroundTint.a <= 0.0h)
        return albedo;
    // the same share GrassPlacement.compute's LayerDensity gives: paint takes its share away from whatever band is under it
    float grassShare = dot(float4(weights), _GrassGroundLayerDensity) * paintShares.x + dot(paintShares.yz, _GrassGroundPaintDensity);
    // the placement's SlopeDensity, from the mesh normal instead of the heightmap's differences, which agree to within the mesh's LOD error
    grassShare *= smoothstep(_GrassGroundSlopeCos.y, _GrassGroundSlopeCos.x, cosSlope);
    return lerp(albedo, _GrassGroundTint.rgb, half(saturate(grassShare)) * _GrassGroundTint.a);
}

SagaSurface SagaSampleTerrainSurface(float3 positionWS, half3 geometricNormalWS, half3 viewDirWS)
{
    // uvs run along world X and Z, so the tangent frame is built from those axes instead of the mesh's tangents, and stays right if the terrain is rotated
    half3 tangentWS = normalize(cross(geometricNormalWS, half3(0.0h, 0.0h, 1.0h)));
    half3 bitangentWS = cross(tangentWS, geometricNormalWS);

    float worldHeight = positionWS.y;
    float2 positionXZ = positionWS.xz;
    // taken outside every branch: inside one, some pixels of a 2x2 quad may not run, which leaves the hardware's mip selection undefined
    float2 positionDdx = ddx(positionXZ);
    float2 positionDdy = ddy(positionXZ);

    // a layer past the count never covers, so the stack stops at the last layer in use and that layer runs to the top of the world
    half coverage1 = SAGA_TERRAIN_COVERAGE(1, SAGA_TERRAIN_SEED_1) * step(1.5, _LayerCount);
    half coverage2 = SAGA_TERRAIN_COVERAGE(2, SAGA_TERRAIN_SEED_2) * step(2.5, _LayerCount);
    half coverage3 = SAGA_TERRAIN_COVERAGE(3, SAGA_TERRAIN_SEED_3) * step(3.5, _LayerCount);

    // each layer covers everything below it, so its coverage removes that share from every lower layer; the four always sum to 1, which is why no height can fall through a gap
    half4 weights;
    weights.w = coverage3;
    weights.z = coverage2 * (1.0h - coverage3);
    weights.y = coverage1 * (1.0h - coverage2) * (1.0h - coverage3);
    weights.x = (1.0h - coverage1) * (1.0h - coverage2) * (1.0h - coverage3);

    // read before the march: paint slots have no relief, so a path painted over a POM layer has to take that layer's relief away with it
    half2 paint = SagaTerrainSamplePaint(positionXZ);
    // metres one pixel spans; noise finer than about two pixels aliases into sparkle, so each slot's breakup fades out between a quarter and a half of its scale
    float pixelFootprint = max(length(positionDdx), length(positionDdy));
    float breakupFade4 = saturate(2.0 - 4.0 * pixelFootprint / max(_Layer4PaintNoiseScale, 0.01));
    float breakupFade5 = saturate(2.0 - 4.0 * pixelFootprint / max(_Layer5PaintNoiseScale, 0.01));
    paint.x = half(SagaTerrainPaintBreakup(paint.x, positionXZ, _Layer4PaintNoise * breakupFade4, _Layer4PaintNoiseScale, SAGA_TERRAIN_PAINT_SEED_1));
    paint.y = half(SagaTerrainPaintBreakup(paint.y, positionXZ, _Layer5PaintNoise * breakupFade5, _Layer5PaintNoiseScale, SAGA_TERRAIN_PAINT_SEED_2));
    half bandShare = half(SagaTerrainPaintShares(paint).x);

    // each layer's POM depth counts by its band share, so relief fades out across a boundary instead of stopping at a seam; paint takes its share out of every band
    float4 parallaxDepths = float4(_Layer0POM * _Layer0POMDepth, _Layer1POM * _Layer1POMDepth, _Layer2POM * _Layer2POMDepth, _Layer3POM * _Layer3POMDepth);
    float parallaxDepth = dot(float4(weights), parallaxDepths) * bandShare;
    // a few centimetres of relief is invisible past a few dozen metres, so the depth fades to zero at POM Distance and those pixels skip the march entirely; the fade spans the last quarter so the cut-off doesn't show as a line on the ground
    float cameraDistance = distance(positionWS, _WorldSpaceCameraPos);
    float fadeEnd = max(_POMFadeEnd, 1e-3);
    parallaxDepth *= 1.0 - saturate((cameraDistance - fadeEnd * 0.75) * rcp(fadeEnd * 0.25));
    // the screen-space cut-off: relief too small on screen to move a pixel fades out the same way, usually well inside POM Distance
    parallaxDepth *= SagaTerrainReliefFade(parallaxDepth, viewDirWS, tangentWS, bitangentWS, geometricNormalWS, positionDdx, positionDdy);

    // where the view ray actually meets the relief; every layer is sampled there, so all of them shift together and stay registered with the height blend
    float2 surfaceXZ = positionXZ;
    half parallaxShadow = 1.0h;
    [branch] if (parallaxDepth > 1e-4)
    {
        // one ray marches the combined surface, so it takes one step count: each POM layer's own counts, averaged by its share among the POM layers here; layers with POM off add no relief and get no say
        float4 parallaxShares = float4(weights) * float4(_Layer0POM, _Layer1POM, _Layer2POM, _Layer3POM);
        parallaxShares *= rcp(max(dot(parallaxShares, 1.0), 1e-4));
        float grazingSteps = dot(parallaxShares, float4(_Layer0POMSteps, _Layer1POMSteps, _Layer2POMSteps, _Layer3POMSteps));
        float headOnSteps = dot(parallaxShares, float4(_Layer0POMMinSteps, _Layer1POMMinSteps, _Layer2POMMinSteps, _Layer3POMMinSteps));
        float hitHeight;
        surfaceXZ = SagaTerrainParallax(positionXZ, positionDdx, positionDdy, weights, parallaxDepth, grazingSteps, headOnSteps,
                                        viewDirWS, tangentWS, bitangentWS, geometricNormalWS, hitHeight);

        // how much of this pixel's relief belongs to layers that want self-shadowing; a rock layer with it on next to a gravel layer with it off shadows only in proportion
        float4 shadowShares = parallaxShares * float4(_Layer0POMShadow, _Layer1POMShadow, _Layer2POMShadow, _Layer3POMShadow);
        float shadowShare = dot(shadowShares, 1.0);
        [branch] if (shadowShare > 1e-3)
        {
            // averaged over the shadowing layers only, so a layer with shadows off can't soften or harden the ones that have them
            float hardness = dot(shadowShares, float4(_Layer0POMShadowHardness, _Layer1POMShadowHardness, _Layer2POMShadowHardness, _Layer3POMShadowHardness)) / shadowShare;
            // _MainLightPosition, not GetMainLight(): this file is compiled before URP's Lighting.hlsl in the forward pass
            // half the view march's steps: the penumbra is soft enough to hide the coarser spacing
            half shadow = SagaTerrainParallaxShadow(surfaceXZ, hitHeight, positionDdx, positionDdy, weights, parallaxDepth,
                                                    grazingSteps * 0.5, headOnSteps * 0.5, hardness,
                                                    _MainLightPosition.xyz, tangentWS, bitangentWS, geometricNormalWS);
            parallaxShadow = lerp(1.0h, shadow, half(shadowShare));
        }
    }

    SagaTerrainLayerUV layerUV0 = SAGA_TERRAIN_UV(0, surfaceXZ);
    SagaTerrainLayerUV layerUV1 = SAGA_TERRAIN_UV(1, surfaceXZ);
    SagaTerrainLayerUV layerUV2 = SAGA_TERRAIN_UV(2, surfaceXZ);
    SagaTerrainLayerUV layerUV3 = SAGA_TERRAIN_UV(3, surfaceXZ);

    // a layer's height map only matters where its band gave it a share, so absent layers skip the fetch; a layer with no share here is never sampled for its surface either, so its hex weights are never read unsharpened
    half4 heights = 0.0h;
    [branch] if (weights.x > 0.0h) heights.x = SAGA_TERRAIN_HEIGHT(0, layerUV0);
    [branch] if (weights.y > 0.0h) heights.y = SAGA_TERRAIN_HEIGHT(1, layerUV1);
    [branch] if (weights.z > 0.0h) heights.z = SAGA_TERRAIN_HEIGHT(2, layerUV2);
    [branch] if (weights.w > 0.0h) heights.w = SAGA_TERRAIN_HEIGHT(3, layerUV3);

    // the boundaries are resolved bottom-up in the same order the bands stack: each layer is laid over everything already resolved beneath it, using only its own boundary's blend settings, so tuning one boundary can't reach another
    half4 blended = half4(1.0h, 0.0h, 0.0h, 0.0h);
    half resolvedHeight = heights.x;
    half overlay = SagaTerrainHeightBlend(coverage1, resolvedHeight, heights.y, _Layer1HeightBlendStrength, _Layer1HeightBlendDepth);
    blended = half4(blended.x * (1.0h - overlay), overlay, 0.0h, 0.0h);
    resolvedHeight = lerp(resolvedHeight, heights.y, overlay);
    overlay = SagaTerrainHeightBlend(coverage2, resolvedHeight, heights.z, _Layer2HeightBlendStrength, _Layer2HeightBlendDepth);
    blended = half4(blended.xy * (1.0h - overlay), overlay, 0.0h);
    resolvedHeight = lerp(resolvedHeight, heights.z, overlay);
    overlay = SagaTerrainHeightBlend(coverage3, resolvedHeight, heights.w, _Layer3HeightBlendStrength, _Layer3HeightBlendDepth);
    blended = half4(blended.xyz * (1.0h - overlay), overlay);
    // the paint slots blend against the bands' finished surface, so the top band has to be folded in too
    resolvedHeight = lerp(resolvedHeight, heights.w, overlay);

    // paint slots stack over the resolved bands exactly as each band stacks over the one below, with the painted amount as coverage, so a painted path's edge breaks up around stones instead of crossfading
    SagaTerrainLayerUV layerUV4 = SAGA_TERRAIN_UV(4, surfaceXZ);
    SagaTerrainLayerUV layerUV5 = SAGA_TERRAIN_UV(5, surfaceXZ);
    half2 paintHeights = 0.0h;
    [branch] if (paint.x > 0.0h) paintHeights.x = SAGA_TERRAIN_HEIGHT(4, layerUV4);
    [branch] if (paint.y > 0.0h) paintHeights.y = SAGA_TERRAIN_HEIGHT(5, layerUV5);

    half2 paintBlended;
    overlay = SagaTerrainHeightBlend(paint.x, resolvedHeight, paintHeights.x, _Layer4HeightBlendStrength, _Layer4HeightBlendDepth);
    blended *= 1.0h - overlay;
    paintBlended.x = overlay;
    resolvedHeight = lerp(resolvedHeight, paintHeights.x, overlay);
    overlay = SagaTerrainHeightBlend(paint.y, resolvedHeight, paintHeights.y, _Layer5HeightBlendStrength, _Layer5HeightBlendDepth);
    blended *= 1.0h - overlay;
    paintBlended.x *= 1.0h - overlay;
    paintBlended.y = overlay;

    SagaTerrainLayer sum = (SagaTerrainLayer)0;
    [branch] if (blended.x > 0.0h) SagaAccumulateTerrainLayer(SAGA_TERRAIN_LAYER(0, layerUV0), blended.x, sum);
    [branch] if (blended.y > 0.0h) SagaAccumulateTerrainLayer(SAGA_TERRAIN_LAYER(1, layerUV1), blended.y, sum);
    [branch] if (blended.z > 0.0h) SagaAccumulateTerrainLayer(SAGA_TERRAIN_LAYER(2, layerUV2), blended.z, sum);
    [branch] if (blended.w > 0.0h) SagaAccumulateTerrainLayer(SAGA_TERRAIN_LAYER(3, layerUV3), blended.w, sum);
    [branch] if (paintBlended.x > 0.0h) SagaAccumulateTerrainLayer(SAGA_TERRAIN_LAYER(4, layerUV4), paintBlended.x, sum);
    [branch] if (paintBlended.y > 0.0h) SagaAccumulateTerrainLayer(SAGA_TERRAIN_LAYER(5, layerUV5), paintBlended.y, sum);

    SagaSurface surface;
    // the band weights before the height blend, as the placement reads them, so the tint follows where clumps are placed rather than where stones poke through
    surface.albedo = SagaTerrainGrassGround(sum.albedo, weights, SagaTerrainPaintShares(paint), geometricNormalWS.y);
    surface.roughness = sum.roughness;
    surface.metallic = sum.metallic;
    surface.ao = sum.ao;
    surface.alpha = 1.0h;
    // Standard's Frag adds emissive unconditionally
    surface.emissive = 0.0h;
    // Standard's lighting applies this to the main light only, the light the march climbed toward
    surface.parallaxShadow = parallaxShadow;

    // a weighted average of tangent-space normals is shorter than unit where layers mix, so it's renormalised before use
    half3 normalTS = normalize(sum.normalTS);
    surface.normalWS = normalize(TransformTangentToWorld(normalTS, half3x3(tangentWS, bitangentWS, geometricNormalWS)));

    return surface;
}

#endif
