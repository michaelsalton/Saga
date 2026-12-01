Shader "Saga/Decal"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)

        [Normal][NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalScale ("Normal Scale", Range(0, 2)) = 1

        [NoScaleOffset] _ORMMap ("ORM (R=AO G=Rough B=Metal)", 2D) = "white" {}
        _Roughness ("Roughness", Range(0, 1)) = 1
        _Metallic ("Metallic", Range(0, 1)) = 0
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1

        _EdgeFade ("Edge Fade (m)", Range(0, 5)) = 0
        _FadeReach ("Fade Reach", Range(0, 1)) = 0
        _Roundness ("Roundness", Range(0, 1)) = 0
        _DepthFade ("Depth Fade (m)", Range(0, 5)) = 0
        _EdgeNoiseScale ("Noise Size (m)", Range(0.01, 2)) = 0.2
        _EdgeNoiseStrength ("Noise Strength", Range(0, 1)) = 0
        _AlbedoOpacity ("Albedo", Range(0, 1)) = 1
        _NormalOpacity ("Normal", Range(0, 1)) = 1
        _SurfaceOpacity ("Roughness, Metallic, Occlusion", Range(0, 1)) = 1

        // URP sorts decal materials by this property, lowest first, so a higher value lands on top
        [IntRange] _DrawOrder ("Draw Order", Range(-50, 50)) = 0

        // URP's projector inspector shows its angle fade slider only for materials that have this property
        [HideInInspector] _DecalAngleFadeSupported ("Angle Fade Supported", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Plane" }

        Pass
        {
            // URP finds the pass by this name; a material without it is skipped by the projector
            Name "DBufferProjector"
            Tags { "LightMode" = "DBufferProjector" }

            // back faces behind the scene surface: the box's far side is still there when the camera stands inside it
            Cull Front
            ZTest Greater
            ZWrite Off

            // rgb accumulates decal * opacity and alpha accumulates (1 - opacity), the pair the receiving shader's lerp expects
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3 glcore
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            // the cyan placeholder an async compile draws would be written into the DBuffer as surface data
            #pragma editor_sync_compilation

            // Saga's receivers only compile the three-target layout, so this always writes all three
            #define _DBUFFER_MRT3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
            #include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Noise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _NormalScale;
                float _Roughness;
                float _Metallic;
                float _OcclusionStrength;
                float _EdgeFade;
                float _FadeReach;
                float _Roundness;
                float _DepthFade;
                float _EdgeNoiseScale;
                float _EdgeNoiseStrength;
                float _AlbedoOpacity;
                float _NormalOpacity;
                float _SurfaceOpacity;
                float _DrawOrder;
            CBUFFER_END

            // per-decal values URP's DecalDrawSystem fills each draw, as an instanced array or a single property-block value
            UNITY_INSTANCING_BUFFER_START(Decal)
                UNITY_DEFINE_INSTANCED_PROP(half4x4, _NormalToWorld)
            UNITY_INSTANCING_BUFFER_END(Decal)

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);
            TEXTURE2D(_ORMMap);
            SAMPLER(sampler_ORMMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            void Frag(Varyings IN, OUTPUT_DBUFFER(outDBuffer))
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // the box's own depth says nothing about where it lands; the scene depth at this pixel is the surface being decorated
                float sceneDepth = LoadSceneDepth(uint2(IN.positionHCS.xy));
            #if !UNITY_REVERSED_Z
                // OpenGL-style clip space runs -1..1 while the depth texture stores 0..1
                sceneDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, sceneDepth);
            #endif
                float2 screenUV = IN.positionHCS.xy * _ScreenSize.zw;
                float3 positionWS = ComputeWorldSpacePosition(screenUV, sceneDepth, UNITY_MATRIX_I_VP);

                // object space here is the projector's unit box, which URP stores with y flipped relative to the texture
                float3 positionDS = TransformWorldToObject(positionWS) * float3(1.0, -1.0, 1.0);
                // surfaces outside the box are behind or beside it on screen but not inside it in the world
                clip(0.5 - Max3(abs(positionDS.x), abs(positionDS.y), abs(positionDS.z)));

                half4x4 normalToWorld = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
                // the projector's UV scale and bias, packed into the row the 3x3 rotation leaves unused, which is how one atlas serves many decals
                float2 uvScale = float2(normalToWorld[3][0], normalToWorld[3][1]);
                float2 uvBias = float2(normalToWorld[3][2], normalToWorld[3][3]);
                float2 uv = (positionDS.xz + 0.5) * uvScale + uvBias;

                // the projector's Fade Factor already multiplied by its draw-distance fade
                half fade = saturate(normalToWorld[0][3]);
                half2 angleFade = half2(normalToWorld[1][3], normalToWorld[2][3]);
                // a negative slope means the projector's angle fade is enabled
                if (angleFade.y < 0.0h)
                {
                    half3 decalNormalWS = half3(normalToWorld[0].z, normalToWorld[1].z, normalToWorld[2].z);
                    half3 sceneNormalWS = normalize(LoadSceneNormals(uint2(IN.positionHCS.xy)));
                    half facing = dot(sceneNormalWS, decalNormalWS);
                    // URP's remap of the projector's start and end angles, folded into one multiply-add
                    fade *= saturate(angleFade.x + angleFade.y * (facing * (facing - 2.0h)));
                }

                // the box's columns are its edges in world space, so their lengths are its size in metres: x and z span the texture, y the projection depth
                float4x4 decalToWorld = GetObjectToWorldMatrix();
                float3 boxSize = float3(length(decalToWorld._m00_m10_m20), length(decalToWorld._m01_m11_m21), length(decalToWorld._m02_m12_m22));
                float3 faceDistance = (0.5 - abs(positionDS)) * boxSize;
                float halfFootprint = min(boxSize.x, boxSize.z) * 0.5;
                // metres to the rim of the ellipse inscribed in the footprint, measured as if it were a circle on the short side: exact on a square decal, slightly compressed along a long one
                float ellipseDistance = (1.0 - length(positionDS.xz * 2.0)) * halfFootprint;
                // Roundness trades the box's straight sides for that ellipse, so the fade's contours go from rectangles to ovals
                float footprintDistance = lerp(min(faceDistance.x, faceDistance.z), ellipseDistance, _Roundness);
                // Fade Reach is a share of the way to the centre, so it scales with each decal's size; Edge Fade is a floor in metres; capped at the centre, floored so the divide stays finite when both are off
                float footprintFadeWidth = clamp(max(_EdgeFade, _FadeReach * halfFootprint), 1e-4, halfFootprint);
                float footprintRamp = saturate(footprintDistance / footprintFadeWidth);
                float depthRamp = saturate(faceDistance.y / max(min(_DepthFade, boxSize.y * 0.5), 1e-4));
                float ramp = footprintRamp * depthRamp;

                [branch] if (_EdgeNoiseStrength > 0.0)
                {
                    // a per-decal offset from its position, so neighbouring decals don't share one pattern; hashed so the noise input stays small and precise
                    float3 decalPositionWS = decalToWorld._m03_m13_m23;
                    float2 noiseOffset = float2(SagaHash21(decalPositionWS.xz), SagaHash21(decalPositionWS.zy)) * 100.0;
                    // sampled in metres across the decal, so Noise Size means the same on small and large decals
                    float2 noiseCoordinate = positionDS.xz * boxSize.xz / max(_EdgeNoiseScale, 1e-3) + noiseOffset;
                    float edgeNoise = SagaFbm(noiseCoordinate, 3, 0.5) * 0.5 + 0.5;
                    // subtracting noise eats into the ramp unevenly; dividing by what's left keeps 0 at the faces and 1 where the ramp is full, so the breakup covers exactly the fade band, which Fade Reach 1 stretches to the centre
                    ramp = saturate((ramp - edgeNoise * _EdgeNoiseStrength) / max(1.0 - _EdgeNoiseStrength, 1e-3));
                }

                // smoothstep rather than the linear ramp: its slope eases to zero at both ends, so there's no bright band where the fade meets full opacity
                fade *= half(smoothstep(0.0, 1.0, ramp));

                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * half4(_BaseColor);
                half3 orm = SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, uv).rgb;
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), half(_NormalScale));
                // the 3x3 holds the box's tangent, bitangent and facing axes, so this is the usual tangent-to-world transform
                half3 normalWS = normalize(mul((half3x3)normalToWorld, normalTS));

                half mask = albedo.a * fade;

                DecalSurfaceData surface;
                ZERO_INITIALIZE(DecalSurfaceData, surface);
                surface.baseColor = half4(albedo.rgb, mask * half(_AlbedoOpacity));
                surface.normalWS = half4(normalWS, mask * half(_NormalOpacity));
                // same ORM conventions as Saga/Standard, so a decal texture set reads like a Standard one
                surface.occlusion = lerp(1.0h, orm.r, half(_OcclusionStrength));
                surface.smoothness = 1.0h - saturate(orm.g * half(_Roughness));
                surface.metallic = saturate(orm.b * half(_Metallic));
                surface.MAOSAlpha = mask * half(_SurfaceOpacity);

                ENCODE_INTO_DBUFFER(surface, outDBuffer);
            }
            ENDHLSL
        }
    }

    CustomEditor "Saga.Rendering.Editor.DecalShaderGUI"
}
