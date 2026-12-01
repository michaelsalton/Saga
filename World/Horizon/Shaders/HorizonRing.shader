Shader "Saga/Horizon Ring"
{
    Properties
    {
        _HillColor ("Hill Color", Color) = (0.18, 0.2, 0.16, 1)
        // stand-in for the air between the camera and the ring; farther rings in a layered set get more
        _Haze ("Haze", Range(0, 1)) = 0.6

        // URP's meta vertex runs uv0 through TRANSFORM_TEX(uv, _BaseMap); undeclared, its tiling would be zero
        [HideInInspector] _BaseMap ("Base Map", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // one layout for every pass, or the SRP Batcher drops the material
        CBUFFER_START(UnityPerMaterial)
            half4 _HillColor;
            half _Haze;
            float4 _BaseMap_ST;
        CBUFFER_END
        ENDHLSL

        // no ShadowCaster: the ring is far past the shadow distance
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Fog.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = half3(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                half3 N = normalize(IN.normalWS);
                Light mainLight = GetMainLight();
                half3 L = mainLight.direction;
                // Lambert plus the global ambient probe SagaTimeOfDay writes, so the hills dim at night and backlight at sunset with the rest of the scene
                half3 lit = _HillColor.rgb * (mainLight.color * saturate(dot(N, L)) + SampleSH(N));
                // the sky behind this pixel, not URP's distance fog: at ring distance URP's fog is close to 1 and would erase the ring entirely
                half3 skyBehind = SagaFogColor(IN.positionWS);
                return half4(lerp(lit, skyBehind, _Haze), 1.0h);
            }
            ENDHLSL
        }

        // effects that read the depth texture (SSAO, SSGI, decals) would otherwise treat the ring as open sky
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            float4 DepthVert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 DepthFrag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = half3(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0h);
            }
            ENDHLSL
        }

        // Surface Cache GI draws every renderer's Meta pass to learn its bounce albedo, and asserts on any material without one
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment HorizonRingFragmentMeta
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

            half4 HorizonRingFragmentMeta(Varyings IN) : SV_Target
            {
                MetaInput metaInput = (MetaInput)0;
                metaInput.Albedo = _HillColor.rgb;
                return UniversalFragmentMeta(IN, metaInput);
            }
            ENDHLSL
        }
    }
}
