#ifndef SAGA_STANDARD_MOTIONVECTORS_PASS_INCLUDED
#define SAGA_STANDARD_MOTIONVECTORS_PASS_INCLUDED

// URP draws this only for renderers that moved or deformed since last frame, unless the SubShader has the AlwaysRenderMotionVectors tag; everything else gets camera motion from depth instead
#pragma multi_compile_instancing
#pragma shader_feature_local_fragment _ALPHATEST_ON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

struct Attributes
{
    float4 positionOS : POSITION;
    // unused by Standard; SAGA_MODIFY_POSITION_WS can displace along it, and the motion must match the drawn position
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    // last frame's vertex position for skinned or blend-shaped meshes; Unity fills it when unity_MotionVectorsParams.x is 1
    float3 positionOld : TEXCOORD4;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionHCS : SV_POSITION;
    // unjittered positions, so TAA's per-frame sub-pixel shake doesn't read as motion
    float4 positionCSNoJitter : TEXCOORD1;
    float4 previousPositionCSNoJitter : TEXCOORD2;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings MotionVectorsVert(Attributes IN)
{
    Varyings OUT = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(IN);
    UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

    // a copy for last frame's position, since the hook may rewrite fields of IN as it runs
    Attributes previousIN = IN;

    float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
    SAGA_MODIFY_POSITION_WS(positionWS, IN);
    OUT.positionHCS = TransformWorldToHClip(positionWS);
    OUT.positionCSNoJitter = mul(_NonJitteredViewProjMatrix, float4(positionWS, 1.0));

    float3 previousPositionOS = (unity_MotionVectorsParams.x == 1) ? IN.positionOld : IN.positionOS.xyz;
    // last frame's object-to-world, so a moved transform shows up as motion
    float3 previousPositionWS = mul(UNITY_PREV_MATRIX_M, float4(previousPositionOS, 1.0)).xyz;
    // last frame's displacement; without its own definition this repeats this frame's, so only the transform and skinning show as motion
    SAGA_MODIFY_PREVIOUS_POSITION_WS(previousPositionWS, previousIN);
    OUT.previousPositionCSNoJitter = mul(_PrevViewProjMatrix, float4(previousPositionWS, 1.0));

    // after the hook, which may rewrite the uv along with the position
    OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
    return OUT;
}

float4 MotionVectorsFrag(Varyings IN) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(IN);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
    // same holes as depth, or a cut-out leaf would stamp its motion onto whatever shows through it
    SAGA_ALPHA_CLIP(IN.uv);
    return float4(CalcNdcMotionVectorFromCsPositions(IN.positionCSNoJitter, IN.previousPositionCSNoJitter), 0, 0);
}

#endif
