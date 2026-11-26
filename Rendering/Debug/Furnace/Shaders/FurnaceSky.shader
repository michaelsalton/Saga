Shader "Saga/FurnaceSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // written by SagaFurnace as a global, so it stays outside UnityPerMaterial; already linear
            float4 _SagaFurnaceSkyColor;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            // the same radiance in every direction: the reference a white, energy-conserving surface must reproduce exactly
            half4 Frag(Varyings IN) : SV_Target
            {
                return half4(_SagaFurnaceSkyColor.rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
