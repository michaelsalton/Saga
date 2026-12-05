Shader "Hidden/Saga/WindView"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        // blended over the frame rather than reading it, since a pass can't sample the colour target it's writing
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "WindView"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.saltbox.saga/World/Wind/Shaders/Wind.hlsl"

            // must match SagaWindDebugView in SagaWind.cs
            #define SAGA_WIND_VIEW_NOISE 1
            #define SAGA_WIND_VIEW_GUST  2

            int _SagaWindView;
            float _SagaWindViewCellSize;
            half _SagaWindViewOpacity;

            // lull blue, average green, gust red
            half3 SagaWindRamp(half value01)
            {
                half3 lull = half3(0.15, 0.25, 0.9);
                half3 calm = half3(0.1, 0.75, 0.9);
                half3 average = half3(0.2, 0.8, 0.25);
                half3 strong = half3(0.95, 0.85, 0.15);
                half3 gust = half3(0.9, 0.3, 0.1);
                // four segments between five stops
                half segment = saturate(value01) * 4.0h;
                half3 color = lerp(lull, calm, saturate(segment));
                color = lerp(color, average, saturate(segment - 1.0h));
                color = lerp(color, strong, saturate(segment - 2.0h));
                return lerp(color, gust, saturate(segment - 3.0h));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float rawDepth = SampleSceneDepth(input.texcoord);
                // the sky has no surface to drape over
                #if UNITY_REVERSED_Z
                if (rawDepth <= 0.0) return 0;
                #else
                if (rawDepth >= 1.0) return 0;
                #endif
                // inverse view-projection takes the pixel's screen position and depth back to the world point it shows
                float3 positionWS = ComputeWorldSpacePosition(input.texcoord, rawDepth, UNITY_MATRIX_I_VP);

                float2 cellCoordinate = positionWS.xz / max(_SagaWindViewCellSize, 0.01);
                // one reading per cell, so each square is a flat colour like a sample grid
                float2 cellCentreXZ = (floor(cellCoordinate) + 0.5) * max(_SagaWindViewCellSize, 0.01);

                half value01;
                if (_SagaWindView == SAGA_WIND_VIEW_NOISE)
                    value01 = half(SagaWindGustNoiseAt(cellCentreXZ, _WindGustOffset));
                else
                    // 0..2 down to 0..1, so average wind lands on the ramp's green
                    value01 = half(SagaWindGustAt(float3(cellCentreXZ.x, 0.0, cellCentreXZ.y), _WindGustOffset) * 0.5);

                float2 cellFraction = frac(cellCoordinate);
                // distance to the nearest edge in pixels, so the line keeps one width near and far
                float2 edgePixels = min(cellFraction, 1.0 - cellFraction) / max(fwidth(cellCoordinate), 1e-5);
                half gridLine = half(saturate(1.0 - min(edgePixels.x, edgePixels.y)));

                half3 color = SagaWindRamp(value01) * (1.0h - 0.6h * gridLine);
                return half4(color, _SagaWindViewOpacity);
            }
            ENDHLSL
        }
    }
}
