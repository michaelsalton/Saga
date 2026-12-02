Shader "Saga/Interaction Beacon"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _Width ("Width", Range(0.05, 2)) = 0.4
        _Height ("Height", Range(0.5, 5)) = 1.8
        // metres the beam starts below its pivot, so uneven ground can't leave a gap under it
        _Sink ("Sink", Range(0, 1)) = 0.3
        // higher is a thinner core with more of the width left as faint glow
        _CoreSharpness ("Core Sharpness", Range(1, 30)) = 8
        // fraction of the beam's height where it starts dissolving upward
        _TopFadeStart ("Top Fade Start", Range(0, 1)) = 0.4
        // metres of depth over which the beam fades into whatever it touches
        _GroundSoftness ("Ground Softness", Range(0.01, 1)) = 0.25
        _NearFadeStart ("Near Fade Start", Range(0, 5)) = 1
        _NearFadeRange ("Near Fade Range", Range(0.01, 5)) = 1.5
        // 1 adds light, 0 lays white over the background; fully additive vanishes against a bright sky
        _Additive ("Additive", Range(0, 1)) = 0.6
        // written per beam by InteractionBeacons through a property block
        [HideInInspector] _Visibility ("Visibility", Range(0, 1)) = 1

        // URP's meta vertex runs uv0 through TRANSFORM_TEX(uv, _BaseMap); undeclared, its tiling would be zero
        [HideInInspector] _BaseMap ("Base Map", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // one layout for every pass, or the SRP Batcher drops the material
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Width;
            float _Height;
            float _Sink;
            half _CoreSharpness;
            half _TopFadeStart;
            float _GroundSoftness;
            float _NearFadeStart;
            float _NearFadeRange;
            half _Additive;
            half _Visibility;
            float4 _BaseMap_ST;
        CBUFFER_END
        ENDHLSL

        // no ShadowCaster or depth passes: light shouldn't cast shadows, and depth-reading effects should see through it
        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            // premultiplied: the shader's alpha picks anywhere between additive and ordinary blending
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Depth.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                // the pivot is the point on the ground the beam stands on
                float3 baseWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 toCamera = _WorldSpaceCameraPos - baseWS;
                // flattened so the beam only turns around its own axis and never leans toward the camera
                toCamera.y = 0.0;
                // zero when the camera is straight overhead, which collapses the quad instead of producing NaNs
                float3 right = SafeNormalize(cross(float3(0.0, 1.0, 0.0), toCamera));
                float heightWS = lerp(-_Sink, _Height, input.uv.y);
                float3 positionWS = baseWS + right * (input.uv.x - 0.5) * _Width + float3(0.0, heightWS, 0.0);

                output.positionHCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.eyeDepth = -TransformWorldToView(positionWS).z;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 0 on the centre line, 1 at either edge
                float acrossBeam = abs(input.uv.x - 0.5) * 2.0;
                // gaussian: bright core that never reaches a visible edge at the quad's border
                half core = exp(-acrossBeam * acrossBeam * _CoreSharpness);
                half topFade = 1.0h - smoothstep(_TopFadeStart, 1.0, input.uv.y);

                // normalized against the render target, so it holds at the pixel camera's internal resolution
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                float sceneDepth = SagaEyeDepth(SagaSampleRawDepth(screenUV));
                // soft particles: zero where the beam meets geometry, so the cut into the ground goes soft
                half groundFade = saturate((sceneDepth - input.eyeDepth) / _GroundSoftness);
                // walking into the beam would otherwise fill the screen with white
                half nearFade = saturate((input.eyeDepth - _NearFadeStart) / _NearFadeRange);
                // fogged-out light adds nothing; mixing toward the fog color would paint a sky-colored slab
                half fogVisibility = 1.0h;
                // same gate URP's own fog blend uses; with fog off the beam must stay fully visible
                if (DistanceFogAvailable() && IsFogEnabled()) fogVisibility = DistanceFogOcclusionFactor(DistanceFogNearToFarZ(input.positionHCS));

                half intensity = core * topFade * groundFade * nearFade * fogVisibility * _Visibility;
                return half4(_Color.rgb * intensity, intensity * (1.0h - _Additive));
            }
            ENDHLSL
        }

        // Surface Cache GI draws every renderer's Meta pass and asserts on any material without one; black so the beam bounces nothing
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment BeaconFragmentMeta
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

            half4 BeaconFragmentMeta(Varyings IN) : SV_Target
            {
                MetaInput metaInput = (MetaInput)0;
                return UniversalFragmentMeta(IN, metaInput);
            }
            ENDHLSL
        }
    }
}
