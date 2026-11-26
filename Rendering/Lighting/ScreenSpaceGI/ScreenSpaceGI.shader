Shader "Saga/ScreenSpaceGI"
{
    // fullscreen debug views of the SSGI chain; the effect itself runs in the Saga*.compute shaders
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "Debug"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDebug

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            int _SagaDebugView;
            float _SagaDebugExposure;

            half4 FragDebug(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // the C# side binds whichever stage the view shows as the blit source
                half4 source = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, input.texcoord, 0);
                // HitFraction
                if (_SagaDebugView == 2)
                    return half4(source.aaa, 1.0h);
                // ColorPyramid is already a lit image, so exposure would only blow it out
                half exposure = _SagaDebugView == 3 ? 1.0h : half(_SagaDebugExposure);
                return half4(source.rgb * exposure, 1.0h);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
