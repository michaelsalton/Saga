Shader "Hidden/Saga/ColorVision"
{
    // daltonization (Fidaner, Lin and Ozguven): simulate what a colour-blind viewer loses, then move that lost difference into channels they can see
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "ColorVision"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // 1 Protanopia, 2 Deuteranopia, 3 Tritanopia; the pass doesn't run at 0
            float _ColorVisionMode;
            float _ColorVisionStrength;

            // RGB to LMS cone response and back, as in the original daltonize work
            static const float3x3 RGBToLMS = float3x3(
                17.8824,    43.5161,   4.11935,
                3.45565,    27.1554,   3.86714,
                0.0299566,  0.184309,  1.46709);
            static const float3x3 LMSToRGB = float3x3(
                 0.0809444479,  -0.130504409,   0.116721066,
                -0.0102485335,   0.0540193266, -0.113614708,
                -0.000365296938, -0.00412161469, 0.693511405);

            // each type rebuilds the missing cone's response from the two that remain
            float3 Simulate(float3 lms, float mode)
            {
                if (mode < 1.5) return float3(2.02344 * lms.y - 2.52581 * lms.z, lms.y, lms.z);
                if (mode < 2.5) return float3(lms.x, 0.494207 * lms.x + 1.24827 * lms.z, lms.z);
                return float3(lms.x, lms.y, -0.395913 * lms.x + 0.801109 * lms.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, input.texcoord);

                // the matrices were fitted to display values, so the linear colour is encoded first and decoded after
                float3 rgb = LinearToSRGB(saturate(col.rgb));
                float3 simulated = mul(LMSToRGB, Simulate(mul(RGBToLMS, rgb), _ColorVisionMode));
                float3 lost = rgb - simulated;
                // the standard error shift: red's loss goes into green and blue, where these viewers still tell colours apart
                float3 shift = float3(0.0, 0.7 * lost.r + lost.g, 0.7 * lost.r + lost.b);
                float3 corrected = saturate(rgb + shift);

                col.rgb = SRGBToLinear(lerp(rgb, corrected, saturate(_ColorVisionStrength)));
                return col;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
