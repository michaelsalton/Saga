#ifndef SAGA_WATER_SSR_INCLUDED
#define SAGA_WATER_SSR_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Depth.hlsl"

#define SAGA_WATER_SSR_STEPS 32
#define SAGA_WATER_SSR_REFINE_STEPS 4
// fraction of the screen over which a hit fades out at the edges
#define SAGA_WATER_SSR_EDGE_FADE 0.1

// xy = screen uv, z = device depth; both are affine along a screen-space line, so the march can lerp them
float3 SagaWaterProjectToScreen(float3 positionWS)
{
    return ComputeNormalizedDeviceCoordinatesWithZ(positionWS, UNITY_MATRIX_VP);
}

// metres the ray point sits behind the depth buffer; positive means behind
float SagaWaterDepthBehindScene(float3 rayScreen)
{
    // point load: filtering would blend near and far depths at silhouettes into a surface that isn't there
    uint2 pixel = min(uint2(rayScreen.xy * _ScreenSize.xy), uint2(_ScreenSize.xy) - 1);
    return SagaEyeDepth(rayScreen.z) - SagaEyeDepth(LoadSceneDepth(pixel));
}

// rgb = reflected colour, a = confidence; 0 means fall back to the probe
half4 SagaWaterScreenSpaceReflection(float3 positionWS, half3 reflectDir, float2 pixelCoord, float maxDistance, float thickness)
{
    float3 positionVS = TransformWorldToView(positionWS);
    float3 reflectVS = TransformWorldToViewDir(reflectDir);
    float rayLength = maxDistance;
    // view space looks down -z; an end point past the near plane projects through w <= 0 to garbage, so stop the ray at the plane
    float nearPlaneZ = -_ProjectionParams.y;
    if (positionVS.z + reflectVS.z * rayLength > nearPlaneZ)
    {
        rayLength = (nearPlaneZ - positionVS.z) / reflectVS.z;
    }

    float3 rayStart = SagaWaterProjectToScreen(positionWS);
    float3 rayEnd = SagaWaterProjectToScreen(positionWS + reflectDir * rayLength);

    // per-pixel start offset turns fixed-step banding into noise that TAA can average
    float jitter = InterleavedGradientNoise(pixelCoord, 0);
    float frontProgress = 0.0;
    float backProgress = -1.0;

    [loop]
    for (int i = 1; i <= SAGA_WATER_SSR_STEPS; i++)
    {
        float progress = (i - jitter) / SAGA_WATER_SSR_STEPS;
        float3 rayScreen = lerp(rayStart, rayEnd, progress);
        if (any(rayScreen.xy < 0.0) || any(rayScreen.xy > 1.0))
        {
            break;
        }

        float behind = SagaWaterDepthBehindScene(rayScreen);
        // further behind than the thickness: the ray passed behind an object rather than into it, so keep going
        if (behind > 0.0 && behind < thickness)
        {
            backProgress = progress;
            break;
        }
        frontProgress = progress;
    }

    if (backProgress < 0.0)
    {
        return 0.0h;
    }

    // binary search between the last step in front and the first behind, so the hit lands on the surface, not up to a step past it
    [unroll]
    for (int j = 0; j < SAGA_WATER_SSR_REFINE_STEPS; j++)
    {
        float middleProgress = 0.5 * (frontProgress + backProgress);
        if (SagaWaterDepthBehindScene(lerp(rayStart, rayEnd, middleProgress)) > 0.0)
        {
            backProgress = middleProgress;
        }
        else
        {
            frontProgress = middleProgress;
        }
    }

    float2 hitUV = lerp(rayStart, rayEnd, backProgress).xy;
    // a hit near the edge goes off screen as the camera turns, so fade it before it pops
    float2 edgeDistance = min(hitUV, 1.0 - hitUV);
    float edgeFade = saturate(min(edgeDistance.x, edgeDistance.y) / SAGA_WATER_SSR_EDGE_FADE);
    // blend out toward max distance so the cutoff isn't a visible line
    float distanceFade = 1.0 - backProgress * backProgress;
    // explicit lod: this runs after a data-dependent loop, where the hardware's mip derivatives are undefined
    half3 hitColor = SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, hitUV, 0).rgb;
    return half4(hitColor, edgeFade * distanceFade);
}

#endif
