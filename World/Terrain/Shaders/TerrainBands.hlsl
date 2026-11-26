#ifndef SAGA_TERRAIN_BANDS_INCLUDED
#define SAGA_TERRAIN_BANDS_INCLUDED

// the height bands on their own, with no textures, so compute (grass placement) can ask where each layer is with the same math the terrain draws with

// each boundary's edge-noise offset, by the layer above it; layer 0 owns no boundary
#define SAGA_TERRAIN_SEED_1 float2(0.0, 0.0)
#define SAGA_TERRAIN_SEED_2 float2(41.7, -13.2)
#define SAGA_TERRAIN_SEED_3 float2(-27.9, 58.4)

// arithmetic hash (Hoskins, "Hash without Sine"); sin-based hashes lose precision at large coordinates and start repeating. The hash, value noise, edge noise, coverage and seeds are mirrored in SagaTerrain.Queries.cs, so a change here must be made there too
float SagaTerrainHash(float2 cell)
{
    float3 scrambled = frac(cell.xyx * 0.1031);
    scrambled += dot(scrambled, scrambled.yzx + 33.33);
    return frac((scrambled.x + scrambled.y) * scrambled.z);
}

// value noise in -1..1: a random value on every grid corner, smoothly interpolated between the four around the point
float SagaTerrainValueNoise(float2 position)
{
    float2 cell = floor(position);
    float2 fraction = frac(position);
    float2 blend = fraction * fraction * (3.0 - 2.0 * fraction);
    float bottom = lerp(SagaTerrainHash(cell), SagaTerrainHash(cell + float2(1.0, 0.0)), blend.x);
    float top = lerp(SagaTerrainHash(cell + float2(0.0, 1.0)), SagaTerrainHash(cell + float2(1.0, 1.0)), blend.x);
    return lerp(bottom, top, blend.y) * 2.0 - 1.0;
}

// a second octave at double frequency roughens the edges so they don't read as smooth blobs; the offset keeps each boundary's wobble uncorrelated with the others
float SagaTerrainEdgeNoise(float2 positionXZ, float noiseScale, float2 seedOffset)
{
    float2 position = positionXZ / max(noiseScale, 0.01) + seedOffset;
    return SagaTerrainValueNoise(position) * 0.67 + SagaTerrainValueNoise(position * 2.03 + 17.1) * 0.33;
}

// 0 below the start height, 1 above it, crossing over a band transitionWidth tall centred on the start
half SagaTerrainCoverage(float worldHeight, float2 positionXZ, float startHeight, float transitionWidth, float edgeNoise, float edgeNoiseScale, float2 seedOffset)
{
    // noise shifts the height being tested, so the boundary wanders up and down the slope instead of following a perfect contour line
    float height = worldHeight + SagaTerrainEdgeNoise(positionXZ, edgeNoiseScale, seedOffset) * edgeNoise;
    float halfWidth = max(transitionWidth, 1e-3) * 0.5;
    return half(smoothstep(startHeight - halfWidth, startHeight + halfWidth, height));
}

#endif
