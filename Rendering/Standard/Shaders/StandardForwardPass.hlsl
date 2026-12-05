#ifndef SAGA_STANDARD_FORWARD_PASS_INCLUDED
#define SAGA_STANDARD_FORWARD_PASS_INCLUDED

#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
#pragma multi_compile_fragment _ _SHADOWS_SOFT
#pragma multi_compile _ _CLUSTER_LIGHT_LOOP
#pragma multi_compile_fog
#pragma multi_compile_instancing

#pragma multi_compile _ LIGHTMAP_ON
#pragma multi_compile _ DIRLIGHTMAP_COMBINED
#pragma multi_compile _ USE_LEGACY_LIGHTMAPS
#pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
#pragma multi_compile _ SHADOWS_SHADOWMASK
#pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
#pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
#pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
#pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
#pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
#pragma multi_compile_fragment _ _SAGA_SSGI
// URP's Surface Cache GI; set by URP's opaque pass whenever that renderer feature produced irradiance this frame
#pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
// set by URP's Decal feature while its DBuffer holds decals; Saga only supports the Albedo Normal MAOS layout, so the other two layouts aren't compiled
#pragma multi_compile_fragment _ _DBUFFER_MRT3

#pragma shader_feature_local_fragment _WORLD_UV
#pragma shader_feature_local_fragment _POM_ON
#pragma shader_feature_local_fragment _POM_SILHOUETTE
#pragma shader_feature_local_fragment _POM_SELF_SHADOW
#pragma shader_feature_local_fragment _EMISSION
#pragma shader_feature_local_fragment _RECEIVE_SHADOWS_OFF
#pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
#pragma shader_feature_local_fragment _DETAIL
#pragma shader_feature_local_fragment _HEX_TILING
#pragma shader_feature_local_fragment _MACRO_VARIATION
#pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
#pragma shader_feature_local_fragment _ALPHATEST_ON
#pragma shader_feature_local_fragment _SPECULAR_AA_OFF
#pragma shader_feature_local_fragment _MULTISCATTER_OFF
#pragma shader_feature_local_fragment _ENERGY_BALANCE_OFF
#pragma shader_feature_local_fragment _SPECULAR_OCCLUSION_OFF

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardLighting.hlsl"
#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardSurface.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Fog.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

#if defined(_SAGA_SSGI)
// a global written by ScreenSpaceGIRenderFeature each frame, so it lives outside UnityPerMaterial
TEXTURE2D(_SagaSSGITexture);
#endif

// a shader that doesn't need every Standard map swaps in its own sampler here; it takes SagaSampleSurface's arguments and returns a SagaSurface
#ifndef SAGA_SAMPLE_SURFACE
#define SAGA_SAMPLE_SURFACE SagaSampleSurface
#endif

#ifndef SAGA_MODIFY_SURFACE
#define SAGA_MODIFY_SURFACE(surf, positionWS)
#endif

#ifndef SAGA_LIGHTING
#define SAGA_LIGHTING SagaStandardLighting
#endif

// a shader drawing with AlphaToMask swaps in its own coverage here, since that pass's output alpha picks the MSAA samples it writes
#ifndef SAGA_OUTPUT_ALPHA
#define SAGA_OUTPUT_ALPHA(alpha) (alpha)
#endif

// data views write the sRGB-decoded value, so after the target's sRGB encode the pixel equals the number: roughness 0.5 reads 128
half3 SagaDisplayData(half3 value)
{
    return SRGBToLinear(value);
}

// lighting-term views have already been masked inside SAGA_LIGHTING, so they pass the lit colour through
half3 SagaSurfaceDebugColor(SagaSurface surf, half3 litColor)
{
    switch (_SagaSurfaceDebug)
    {
        // albedo is a colour, already linear, so it shows as authored
        case SAGA_SURFACE_DEBUG_ALBEDO:            return surf.albedo;
        case SAGA_SURFACE_DEBUG_NORMAL:            return SagaDisplayData(surf.normalWS * 0.5h + 0.5h);
        // after specular AA, so it shows the roughness the lighting saw
        case SAGA_SURFACE_DEBUG_ROUGHNESS:         return SagaDisplayData(surf.roughness.xxx);
        case SAGA_SURFACE_DEBUG_METALLIC:          return SagaDisplayData(surf.metallic.xxx);
        case SAGA_SURFACE_DEBUG_AMBIENT_OCCLUSION: return SagaDisplayData(surf.ao.xxx);
        default:                                   return litColor;
    }
}

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    float2 staticLightmapUV : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionHCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3  normalWS : TEXCOORD1;
    half4  tangentWS : TEXCOORD2;
    float2 uv : TEXCOORD3;
    half   fogFactor : TEXCOORD4;

    DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 5);
#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD6;
#endif

    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings Vert(Attributes IN)
{
    Varyings OUT = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(IN);
    UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

    float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
    SAGA_MODIFY_POSITION_WS(positionWS, IN);
    float4 positionCS = TransformWorldToHClip(positionWS);
    VertexNormalInputs n = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

    OUT.positionHCS = positionCS;
    OUT.positionWS = positionWS;
    OUT.normalWS = half3(n.normalWS);
    OUT.tangentWS = half4(n.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
    OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
    OUT.fogFactor = half(ComputeFogFactor(positionCS.z));

    OUTPUT_LIGHTMAP_UV(IN.staticLightmapUV, unity_LightmapST, OUT.staticLightmapUV);
    OUTPUT_SH4(positionWS, OUT.normalWS.xyz,
               GetWorldSpaceNormalizeViewDir(positionWS),
               OUT.vertexSH, OUT.probeOcclusion);

    return OUT;
}

half4 Frag(Varyings IN, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_TARGET
{
    UNITY_SETUP_INSTANCE_ID(IN);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);

    SAGA_ALPHA_CLIP(IN.uv);
    
    half faceSign = IS_FRONT_VFACE(frontFace, 1.0h, -1.0h);
    SagaSurface surf = SAGA_SAMPLE_SURFACE(IN.uv, IN.positionWS, IN.normalWS, IN.tangentWS, viewDirWS, faceSign);

    SAGA_MODIFY_SURFACE(surf, IN.positionWS);

    // transparents aren't in the depth prepass, so the DBuffer under them holds decals projected onto whatever opaque is behind
#if defined(_DBUFFER) && !defined(_SURFACE_TYPE_TRANSPARENT)
    // the DBuffer stores smoothness, so roughness converts over and back
    half smoothness = 1.0h - surf.roughness;
    ApplyDecalMetallic(IN.positionHCS, surf.albedo, surf.normalWS, surf.metallic, surf.ao, smoothness);
    surf.roughness = 1.0h - smoothness;
#endif

    InputData inputData  = (InputData)0;
    inputData.positionWS  = IN.positionWS;
    inputData.normalWS = surf.normalWS;
    inputData.viewDirectionWS = viewDirWS;
    inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionHCS);

#if defined(_SCREEN_SPACE_IRRADIANCE)
    // URP's surface cache replaces probes and lightmaps; this keyword redefines SAMPLE_GI to the 3-argument form, so the other branches can't compile here
    inputData.bakedGI = SAMPLE_GI(_ScreenSpaceIrradiance, IN.positionHCS.xy, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(IN.staticLightmapUV);
#elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
    inputData.bakedGI = SAMPLE_GI(IN.vertexSH,
                                  GetAbsolutePositionWS(inputData.positionWS),
                                  inputData.normalWS,
                                  inputData.viewDirectionWS,
                                  IN.positionHCS.xy,
                                  IN.probeOcclusion,
                                  inputData.shadowMask);
#else
    inputData.bakedGI = SAMPLE_GI(IN.staticLightmapUV, IN.vertexSH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(IN.staticLightmapUV);
#endif

#if defined(_SAGA_SSGI)
    half4 screenGI = SAMPLE_TEXTURE2D_LOD(_SagaSSGITexture, sampler_LinearClamp, inputData.normalizedScreenSpaceUV, 0);
    // rays that hit replace the fallback for their share of the hemisphere; rays that missed keep it, which is the surface cache when that's on and probes otherwise
    inputData.bakedGI = screenGI.rgb + inputData.bakedGI * (1.0h - screenGI.a);
#endif

    #if !defined(_SPECULAR_AA_OFF)
        surf.roughness = SagaSpecularAA(surf.roughness, surf.normalWS);
    #endif

    // interpolation shortens unit normals, which would weaken the horizon fade
    half3 geometricNormalWS = normalize(IN.normalWS);
    half3 col = SAGA_LIGHTING(inputData, geometricNormalWS, surf.albedo, surf.metallic, surf.roughness, surf.ao, surf.parallaxShadow);

    // returns before emission and fog, which belong to none of the terms being inspected
    if (_SagaSurfaceDebug != SAGA_SURFACE_DEBUG_OFF)
        return half4(SagaSurfaceDebugColor(surf, col), SAGA_OUTPUT_ALPHA(1.0h));

    col += surf.emissive;

    col = SagaMixFog(col, IN.positionWS, IN.fogFactor);

    #if defined(_SURFACE_TYPE_TRANSPARENT)
        half alpha = surf.alpha;
    #else
        half alpha = 1.0h;
    #endif

        return half4(col, SAGA_OUTPUT_ALPHA(alpha));
    }
#endif
