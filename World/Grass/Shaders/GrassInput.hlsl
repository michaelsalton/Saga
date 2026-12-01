#ifndef SAGA_GRASS_INPUT_INCLUDED
#define SAGA_GRASS_INPUT_INCLUDED

// both must exist before Standard's input and passes are included, since the macros are expanded inside them
#define SAGA_EXTRA_MATERIAL_PROPERTIES float _BranchResponse; float _FlutterResponse; float _GrassClumpHeight; half4 _DryTint; half _DryAmount; float _DryPatchSize; half _BrightnessVariation; half4 _TransmissionTint; half _TransmissionScale; half _TransmissionPower; half _TransmissionDistortion; float _TerrainNormalStart; float _TerrainNormalEnd; float _EdgeFadeStart; float _EdgeFadeEnd; float _CameraLean; float _CameraLeanRadius; half _RootShade; float _RootShadeHeight;
// every Standard pass calls SAGA_ALPHA_CLIP(IN.uv) in a fragment whose input is named IN, so the clip position is read from there; the shadow pass swaps back to the plain clip
#define SAGA_ALPHA_CLIP(uv) SagaGrassAlphaClip(uv, IN.positionHCS)
// field by field: SagaSurface is declared after this file, so a function here can't take the whole struct
#define SAGA_MODIFY_SURFACE(surf, positionWS) surf.albedo = SagaGrassVariation(surf.albedo); surf.normalWS = SagaGrassBlendTerrainNormal(surf.normalWS)
#define SAGA_MODIFY_POSITION_WS(positionWS, IN) positionWS = SagaGrassGroundedWind(SagaWindNow(), _GrassCameraPosition, positionWS, IN.positionOS.y, TransformObjectToWorldNormal(IN.normalOS))
// both things that move grass, as they were last frame: the wind, and the camera it leans away from
#define SAGA_MODIFY_PREVIOUS_POSITION_WS(positionWS, IN) positionWS = SagaGrassGroundedWind(SagaWindPrevious(), _GrassCameraPositionPrevious, positionWS, IN.positionOS.y, TransformObjectToWorldNormal(IN.normalOS))

#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardInput.hlsl"
#include "Packages/com.saltbox.saga/World/Wind/Shaders/Wind.hlsl"

// matches SagaGrass.GrassInstance field for field
struct SagaGrassInstance
{
    float3 position;
    float yaw;
    float scale;
    // heightmap rise over run at the root, for the normal the terrain shades with
    float2 terrainGradient;
    // vertical squash on top of scale, 1 standing and lower where paths trample it
    float height;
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

// named by every pass's instancing_options pragma; UNITY_SETUP_INSTANCE_ID runs it before the vertex shader reads any matrix, so Standard's passes draw each clump at its own transform unchanged
void SagaGrassSetupInstance()
{
#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    SagaGrassInstance instance = _GrassInstances[unity_InstanceID];
    float sinYaw, cosYaw;
    sincos(instance.yaw, sinYaw, cosYaw);
    float scale = instance.scale;
    float verticalScale = scale * instance.height;
    float3 position = instance.position;

    // yaw about +Y, scale across and its squashed share up, translation in the last column
    unity_ObjectToWorld = float4x4(
        cosYaw * scale,  0,             sinYaw * scale, position.x,
        0,               verticalScale, 0,              position.y,
        -sinYaw * scale, 0,             cosYaw * scale, position.z,
        0,               0,             0,              1);

    // a rotation's inverse is its transpose and a scale's is its reciprocal, so the inverse is built directly instead of by a general 4x4 inverse; it also carries normals, so a squashed clump's normals tip upward as they should
    float inverseScale = rcp(scale);
    float inverseVerticalScale = rcp(verticalScale);
    unity_WorldToObject = float4x4(
        cosYaw * inverseScale, 0,                    -sinYaw * inverseScale, -(cosYaw * position.x - sinYaw * position.z) * inverseScale,
        0,                     inverseVerticalScale, 0,                      -position.y * inverseVerticalScale,
        sinYaw * inverseScale, 0,                    cosYaw * inverseScale,  -(sinYaw * position.x + cosYaw * position.z) * inverseScale,
        0,                     0,                    0,                      1);

    // a clump never moves, so last frame's matrix is this one; left alone it would be the indirect draw's own, which knows nothing of instances
    unity_MatrixPreviousM = unity_ObjectToWorld;
    unity_MatrixPreviousMI = unity_WorldToObject;
#endif
}

half3 SagaGrassVariation(half3 albedo)
{
    // the root the setup function wrote; every pixel of a clump reads the same one, so a clump is one colour however the wind bends it
    float3 rootWS = GetObjectToWorldMatrix()._m03_m13_m23;

    float patchNoise = SagaValueNoise(rootWS.xz / max(_DryPatchSize, 0.01)) * 0.5 + 0.5;
    // value noise clusters around 0.5, so stretch it or every patch comes out half dry
    half dryness = half(smoothstep(0.35, 0.65, patchNoise));
    albedo = lerp(albedo, albedo * _DryTint.rgb, dryness * _DryAmount);

    half brightness = 1.0h + half(SagaHash21(rootWS.xz) * 2.0 - 1.0) * _BrightnessVariation;
    return albedo * brightness;
}

// written at the top of the forward fragment and read back as its output alpha; Standard's Frag has no variable that carries it between the two
static half sagaGrassCoverage = 1.0h;

// a card seen edge-on is a thin line that gives the clump away, so it dissolves before it gets there and the cards facing the camera fill in; 1 face-on, 0 edge-on
half SagaGrassFacingVisibility(float4 positionHCS)
{
    // rebuilt from the pixel's screen position and depth, which every pass has, instead of a world position only the forward pass carries
    float3 positionWS = ComputeWorldSpacePosition(GetNormalizedScreenSpaceUV(positionHCS), positionHCS.z, UNITY_MATRIX_I_VP);
    // the drawn triangle's flat normal, so it follows the card as the wind bends it; either face can be the one seen, so its sign doesn't matter
    float3 faceNormal = normalize(cross(ddy(positionWS), ddx(positionWS)));
    // the cosine between the card's normal and the line of sight
    float facing = abs(dot(faceNormal, normalize(_WorldSpaceCameraPos - positionWS)));
    return half(saturate((facing - _EdgeFadeEnd) / max(_EdgeFadeStart - _EdgeFadeEnd, 1e-3)));
}

// share of the pixel's MSAA samples the blade should cover (Golus, "Anti-aliased Alpha Test: The Esoteric Alpha To Coverage")
half SagaGrassCoverage(float2 uv, float4 positionHCS)
{
#if defined(_ALPHATEST_ON)
    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * half(_BaseColor.a);
    // fwidth is how far alpha moves to the next pixel: up close a blade edge ramps over many pixels and far away under one, so dividing by it makes every edge one pixel wide with the cutoff at its middle
    half coverage = saturate((alpha - half(_Cutoff)) / max(fwidth(alpha), 1e-4h) + 0.5h);
    // after the sharpening, which would otherwise turn the dissolve back into a hard edge sweeping across the card
    return coverage * SagaGrassFacingVisibility(positionHCS);
#else
    return 1.0h;
#endif
}

// forward pass: the coverage leaves as output alpha for AlphaToMask; pixels no sample would keep are discarded so a quad with nothing to draw stops before lighting
void SagaGrassCoverageClip(float2 uv, float4 positionHCS)
{
    sagaGrassCoverage = SagaGrassCoverage(uv, positionHCS);
    clip(sagaGrassCoverage - 1e-3h);
}

// passes with one sample per pixel (depth texture, motion vectors) keep what the colour pass covers at least half of, so their edges sit on the drawn blade's
void SagaGrassAlphaClip(float2 uv, float4 positionHCS)
{
#if defined(_ALPHATEST_ON)
    clip(SagaGrassCoverage(uv, positionHCS) - 0.5h);
#endif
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

float3 SagaGrassWind(SagaWindClock clock, float3 cameraPositionWS, float3 positionWS, float heightOS, float3 normalWS)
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
    positionWS = baseWS + baseToLeaned * (stemHeight * rsqrt(max(dot(baseToLeaned, baseToLeaned), 1e-6)));

    // squared so the roots stay planted and the tips carry the lean
    float bendWeight = Sq(height01);
    // a clump has no canopy radius, so the crosswind sway rides on height alone
    float branchWeight = height01 * _BranchResponse;
    float flutterWeight = height01 * _FlutterResponse;
    return SagaApplyWindAt(clock, positionWS, normalWS, pivotWS, bendWeight, branchWeight, flutterWeight);
}

float SagaGrassGroundHeight(float2 positionXZ)
{
    float2 terrainUV = (positionXZ - _GrassTerrainBounds.xy) / _GrassTerrainBounds.z;
    // texel 0 sits on the terrain's edge, the same remap the placement compute uses, so a card's ground and its clump's root agree
    float2 heightmapUV = (terrainUV * (_GrassHeightmapTexelSize.zw - 1.0) + 0.5) * _GrassHeightmapTexelSize.xy;
    return SAMPLE_TEXTURE2D_LOD(_GrassHeightmap, sampler_GrassHeightmap, heightmapUV, 0).r + _GrassTerrainBounds.w;
}

// light reaching a blade's lower part has come through the blades above it, so a clump darkens toward its roots; 1 above the shaded band, 1 - Root Shade at the ground
half SagaGrassRootShade(float3 positionWS)
{
    // from the ground under this pixel, not the clump root: every vertex was moved to its own ground height, so on a slope the root's height is off by the slope times the distance from it
    float heightAboveGround = positionWS.y - SagaGrassGroundHeight(positionWS.xz);
    // the setup function's vertical scale, so a trampled clump shades over its squashed height
    float clumpHeightWS = _GrassClumpHeight * GetObjectToWorldMatrix()._m11;
    float height01 = heightAboveGround * rcp(max(clumpHeightWS * _RootShadeHeight, 1e-4));
    return lerp(1.0h - _RootShade, 1.0h, half(smoothstep(0.0, 1.0, saturate(height01))));
}

// every vertex shifted by its own ground's height above the clump root, so each card's bottom edge follows the slope while its blades stay upright
float3 SagaGrassGroundedWind(SagaWindClock clock, float3 cameraPositionWS, float3 positionWS, float heightOS, float3 normalWS)
{
    // sampled at rest, so a swaying tip doesn't ride over bumps in the ground beneath it
    float groundHeight = SagaGrassGroundHeight(positionWS.xz);
    float rootHeight = GetObjectToWorldMatrix()._m13;
    positionWS = SagaGrassWind(clock, cameraPositionWS, positionWS, heightOS, normalWS);
    // after the wind, which measures stem height from the clump root and would over-lean a lowered card
    positionWS.y += groundHeight - rootHeight;
    return positionWS;
}

#endif
