#ifndef SAGA_GRASS_DEFORMATION_INCLUDED
#define SAGA_GRASS_DEFORMATION_INCLUDED

#include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassInput.hlsl"
#include "Packages/com.saltbox.saga/World/Wind/Shaders/Wind.hlsl"

float3 SagaGrassWind(SagaWindClock clock, float3 positionWS, float heightOS)
{
    
}

float3 SagaGrassCameraLean(float3 cameraPositionWS, float3 positionWS, float heightOS)
{
    // from the vertex's own height in the clump mesh: unity_RendererBounds spans the whole indirect draw, so Foliage's bounds-based height would give each clump a different slice of one big range
    float height01 = saturate(heightOS * rcp(max(_GrassClumpHeight, 1e-4)));
    // translation column of the per-instance matrix the setup function just wrote
    float3 pivotWS = GetObjectToWorldMatrix()._m03_m13_m23;

    // from the camera's position, not its facing, so turning on the spot leaves the grass still and only walking parts it
    float3 awayFromCamera = float3(pivotWS.x - cameraPositionWS.x, 0.0, pivotWS.z - cameraPositionWS.z);
    float horizontalDistance = length(awayFromCamera);
    // full lean near the camera, none past the radius; the inner ramp stops the direction spinning as the camera passes over a root
    float lean = _CameraLean * (1.0 - smoothstep(_CameraLeanRadius * 0.5, _CameraLeanRadius, horizontalDistance)) * saturate(horizontalDistance * 4.0);
    // the point at root height directly under this vertex; a card bends along its own width instead of every vertex swinging around the clump centre, which twists wide cards seen edge-on
    float3 baseWS = float3(positionWS.x, pivotWS.y, positionWS.z);
    float stemHeight = positionWS.y - pivotWS.y;
    // scaled by height above the root so the roots stay planted and the cards arc instead of tipping
    float3 leanedWS = positionWS + awayFromCamera * (rcp(max(horizontalDistance, 1e-4)) * lean * height01 * stemHeight);
    // back to the vertex's own height above its base, so the card leans without stretching
    float3 baseToLeaned = leanedWS - baseWS;
    return baseWS + baseToLeaned * (stemHeight * rsqrt(max(dot(baseToLeaned, baseToLeaned), 1e-6)));
}

// every vertex shifted by its own ground's height above the clump root, so each card's bottom edge follows the slope while its blades stay upright
float3 SagaGrassGroundedLean(float3 cameraPositionWS, float3 positionWS, float heightOS)
{
    // sampled at rest, so a leaning tip doesn't ride over bumps in the ground beneath it
    float groundHeight = SagaGrassGroundHeight(positionWS.xz);
    float rootHeight = GetObjectToWorldMatrix()._m13;
    positionWS = SagaGrassCameraLean(cameraPositionWS, positionWS, heightOS);
    // after the lean, which measures stem height from the clump root and would over-lean a lowered card
    positionWS.y += groundHeight - rootHeight;
    return positionWS;
}

#endif
