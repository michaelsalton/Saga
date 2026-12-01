#ifndef SAGA_CLUTTER_INPUT_INCLUDED
#define SAGA_CLUTTER_INPUT_INCLUDED

// both must exist before Standard's input and forward pass are included, since the macros are expanded inside them
#define SAGA_EXTRA_MATERIAL_PROPERTIES half _BrightnessVariation;
#define SAGA_MODIFY_SURFACE(surf, positionWS) surf.albedo = SagaClutterVariation(surf.albedo)

#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardInput.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Noise.hlsl"

// matches SagaClutter.ClutterInstance and ClutterPlacement.compute field for field
struct SagaClutterInstance
{
    // already sunk into the ground by the layer's embed depth
    float3 position;
    float yaw;
    // the mesh's +Y in world space: the terrain normal, or partway back to vertical
    float3 up;
    float scale;
};

#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
StructuredBuffer<SagaClutterInstance> _ClutterInstances;
#endif

// named by every pass's instancing_options pragma; UNITY_SETUP_INSTANCE_ID runs it before the vertex shader reads any matrix, so Standard's passes draw each pebble at its own transform unchanged
void SagaClutterSetupInstance()
{
#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    SagaClutterInstance instance = _ClutterInstances[unity_InstanceID];
    float3 up = instance.up;

    float sinYaw, cosYaw;
    sincos(instance.yaw, sinYaw, cosYaw);
    // yaw picks a heading on flat ground; the crosses tilt it into the plane under up so the basis stays orthonormal
    float3 right = normalize(cross(up, float3(sinYaw, 0.0, cosYaw)));
    float3 forward = cross(right, up);

    float scale = instance.scale;
    float3 position = instance.position;

    // basis vectors as columns, so object +X/+Y/+Z land on right/up/forward
    unity_ObjectToWorld = float4x4(
        right.x * scale, up.x * scale, forward.x * scale, position.x,
        right.y * scale, up.y * scale, forward.y * scale, position.y,
        right.z * scale, up.z * scale, forward.z * scale, position.z,
        0,               0,            0,                 1);

    // a rotation's inverse is its transpose and a uniform scale's is its reciprocal, so no general 4x4 inverse; the translation is the position rotated back into the basis
    float inverseScale = rcp(scale);
    unity_WorldToObject = float4x4(
        right.x * inverseScale,   right.y * inverseScale,   right.z * inverseScale,   -dot(right, position) * inverseScale,
        up.x * inverseScale,      up.y * inverseScale,      up.z * inverseScale,      -dot(up, position) * inverseScale,
        forward.x * inverseScale, forward.y * inverseScale, forward.z * inverseScale, -dot(forward, position) * inverseScale,
        0,                        0,                        0,                        1);

    // a pebble never moves; left alone these would be the indirect draw's own, which knows nothing of instances
    unity_MatrixPreviousM = unity_ObjectToWorld;
    unity_MatrixPreviousMI = unity_WorldToObject;
#endif
}

// one mesh repeated hundreds of times reads as copies; a per-pebble brightness from its root breaks that up without more meshes
half3 SagaClutterVariation(half3 albedo)
{
    // the position the setup function wrote, the same for every pixel of one pebble
    float3 rootWS = GetObjectToWorldMatrix()._m03_m13_m23;
    half brightness = 1.0h + half(SagaHash21(rootWS.xz) * 2.0 - 1.0) * _BrightnessVariation;
    return albedo * brightness;
}

#endif
