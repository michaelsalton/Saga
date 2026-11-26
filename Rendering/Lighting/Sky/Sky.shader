Shader "Saga/Sky"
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
            // Unity's no-sun-disc switch: surface cache GI sets it while capturing the sky, since the directional light already carries the disc's energy
            #pragma multi_compile_local _ _SUNDISK_NONE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // the gradient and sun glow live there so fog draws the same sky this shader does
            #include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Sky.hlsl"

            // disc-only globals from SagaTimeOfDay; the rest are declared in Sky.hlsl
            float4 _SagaMoonDirection;
            float4 _SagaSunDiscColor;
            float4 _SagaMoonDiscColor;
            float4 _SagaMoonParams;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 viewDirection : TEXCOORD0;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                // the skybox mesh is centred on the camera and never rotated, so a vertex's position is the direction to it
                OUT.viewDirection = IN.positionOS.xyz;
                return OUT;
            }

            float Disc(float cosAngle, float4 params)
            {
                // cosine falls as the angle grows, so the soft edge's cosine is the lower bound
                return smoothstep(params.y, params.x, cosAngle);
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float3 viewDirection = normalize(IN.viewDirection);
                float height = viewDirection.y;

                float3 color = SagaSkyRadiance(viewDirection);

                float sunCos = dot(viewDirection, _SagaSunDirection.xyz);
                float moonCos = dot(viewDirection, _SagaMoonDirection.xyz);

            #if !defined(_SUNDISK_NONE)
                // discs sit behind the ground; the glow is haze in front of it and is left unmasked
                float aboveHorizon = smoothstep(-0.005, 0.005, height);
                color += _SagaSunDiscColor.rgb * Disc(sunCos, _SagaSunParams) * aboveHorizon;
                // the moon is the directional light at night, so it drops out with the sun disc
                color += _SagaMoonDiscColor.rgb * Disc(moonCos, _SagaMoonParams) * aboveHorizon;
            #endif

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
