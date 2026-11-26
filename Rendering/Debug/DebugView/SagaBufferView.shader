Shader "Hidden/Saga/BufferView"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "BufferView"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // must match SagaBufferDebugView in SagaDebugView.cs
            #define SAGA_BUFFER_DEBUG_DEPTH             1
            #define SAGA_BUFFER_DEBUG_NORMALS           2
            #define SAGA_BUFFER_DEBUG_MOTION_VECTORS    3
            #define SAGA_BUFFER_DEBUG_AMBIENT_OCCLUSION 4

            // motion vectors are UV offsets per frame, a few thousandths at walking speed, so they're scaled up to be visible
            #define MOTION_VECTOR_GAIN 50.0

            int _SagaBufferView;
            // metres of eye depth that map to white
            float _SagaBufferViewDepthRange;

            half4 Frag(Varyings input) : SV_Target
            {
                // point sampling: blending neighbouring depths or normals would invent values no surface has
                float4 texel = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, input.texcoord);

                float3 value;
                if (_SagaBufferView == SAGA_BUFFER_DEBUG_DEPTH)
                {
                    // the stored value is nonlinear (and reversed on most platforms), so it's unprojected to metres before display
                    float eyeDepth = LinearEyeDepth(texel.r, _ZBufferParams);
                    value = saturate(eyeDepth / _SagaBufferViewDepthRange).xxx;
                }
                else if (_SagaBufferView == SAGA_BUFFER_DEBUG_NORMALS)
                {
                    value = texel.xyz * 0.5 + 0.5;
                }
                else if (_SagaBufferView == SAGA_BUFFER_DEBUG_MOTION_VECTORS)
                {
                    // mid-grey is still; red and green lean toward the direction of screen motion
                    value = float3(texel.xy * MOTION_VECTOR_GAIN + 0.5, 0.5);
                }
                else
                {
                    value = texel.rrr;
                }

                // decoded so that after the target's sRGB encode the pixel equals the stored number
                return half4(SRGBToLinear(value), 1.0);
            }
            ENDHLSL
        }
    }
}
