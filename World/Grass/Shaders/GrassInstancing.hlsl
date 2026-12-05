#ifndef SAGA_GRASS_INSTANCING_INCLUDED
#define SAGA_GRASS_INSTANCING_INCLUDED

#include "Packages/com.saltbox.saga/World/Grass/Shaders/GrassInput.hlsl"

// named by every pass's instancing_options pragma; UNITY_SETUP_INSTANCE_ID runs it before the vertex shader reads any matrix, so Standard's passes draw each clump at its own transform unchanged
void SagaGrassSetupInstance()
{
#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    SagaGrassInstance instance = _GrassInstances[unity_InstanceID];
    float sinYaw, cosYaw;
    sincos(instance.yaw, sinYaw, cosYaw);
    float widthScale = instance.widthScale;
    float heightScale = instance.heightScale;
    float3 position = instance.position;

    // yaw about +Y, width scale across and height scale up, translation in the last column
    unity_ObjectToWorld = float4x4(
        cosYaw * widthScale,  0,           sinYaw * widthScale, position.x,
        0,                    heightScale, 0,                   position.y,
        -sinYaw * widthScale, 0,           cosYaw * widthScale, position.z,
        0,                    0,           0,                   1);

    // a rotation's inverse is its transpose and a scale's is its reciprocal, so the inverse is built directly instead of by a general 4x4 inverse; it also carries normals, so a squashed clump's normals tip upward and a stretched one's tip sideways
    float inverseWidthScale = rcp(widthScale);
    float inverseHeightScale = rcp(heightScale);
    unity_WorldToObject = float4x4(
        cosYaw * inverseWidthScale, 0,                  -sinYaw * inverseWidthScale, -(cosYaw * position.x - sinYaw * position.z) * inverseWidthScale,
        0,                          inverseHeightScale, 0,                           -position.y * inverseHeightScale,
        sinYaw * inverseWidthScale, 0,                  cosYaw * inverseWidthScale,  -(sinYaw * position.x + cosYaw * position.z) * inverseWidthScale,
        0,                          0,                  0,                           1);

    // a clump never moves, so last frame's matrix is this one; left alone it would be the indirect draw's own, which knows nothing of instances
    unity_MatrixPreviousM = unity_ObjectToWorld;
    unity_MatrixPreviousMI = unity_WorldToObject;
#endif
}

#endif
