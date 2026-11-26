Shader "Saga/Underwater"
{
    // full-screen water volume for a camera under the surface: absorption and in-scatter along each pixel's wet stretch of ray
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "Underwater"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // the fog keywords, so SagaWaterRemoveFog strips the same air fog the scene was drawn with
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.saltbox.saga/World/Water/Shaders/WaterCommon.hlsl"

            // set by UnderwaterPass from the water body the camera is in; plain globals, outside any UnityPerMaterial
            float _SagaUnderwaterHeight;
            float _SagaUnderwaterDensity;
            half4 _SagaUnderwaterScatterColor;
            // 1 to weight the sun's in-scatter by viewing angle, 0 when the water material has Scatter Phase Function off
            float _SagaUnderwaterPhase;
            // a full-screen triangle has no renderer, so the per-object SH and light constants a mesh would get aren't bound; C# sends both
            half3 _SagaUnderwaterAmbient;
            half3 _SagaUnderwaterSunColor;
            // unit vector toward the sun
            float3 _SagaUnderwaterSunDirection;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 sceneColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                // where this pixel's ray starts, on the near plane; the camera position would be wrong for the ortho pixel camera, whose rays don't meet at a point
                float3 nearPoint = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                // per pixel, so a lens straddling the surface splits along the waterline instead of switching all at once
                if (nearPoint.y >= _SagaUnderwaterHeight)
                    return sceneColor;

                #if UNITY_REVERSED_Z
                float deviceDepth = SampleSceneDepth(uv);
                #else
                // OpenGL's clip z runs -1 to 1 but the depth texture stores 0 to 1
                float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, SampleSceneDepth(uv));
                #endif
                float3 scenePoint = ComputeWorldSpacePosition(uv, deviceDepth, UNITY_MATRIX_I_VP);

                float3 ray = scenePoint - nearPoint;
                // rays heading up leave the water where they cross the surface height; rays heading down stay wet the whole way
                float wetFraction = ray.y > 0.0 ? saturate((_SagaUnderwaterHeight - nearPoint.y) / ray.y) : 1.0;
                float pathLength = length(ray) * wetFraction;
                float3 viewDirection = ray / max(length(ray), 1e-5);

                // sunlight bends toward vertical entering the water, so it crosses less water reaching a given depth than its elevation suggests
                float3 sunInWater = refract(-_SagaUnderwaterSunDirection, float3(0.0, 1.0, 0.0), 1.0 / SAGA_WATER_IOR);
                float sunCosine = max(-sunInWater.y, 0.1);
                float cameraDepth = _SagaUnderwaterHeight - nearPoint.y;

                // the surface draws a submerged point lit by sunlight that crossed this much water on the way down; the forward pass lit it as if dry
                float pointDepth = max(_SagaUnderwaterHeight - scenePoint.y, 0.0);
                half3 pointTransmittance = exp(-SAGA_WATER_ABSORPTION * _SagaUnderwaterDensity * (pathLength + pointDepth / sunCosine));
                // a point above the surface keeps its air fog: only the wet stretch of its ray belongs to the water
                half3 clearColor = wetFraction < 1.0 ? sceneColor.rgb : SagaWaterRemoveFog(sceneColor.rgb, scenePoint);

                // light scattering into the ray was dimmed reaching the camera's depth, so the water glow darkens as you dive; the camera's depth stands in for every point along the ray
                half3 sunReach = exp(-SAGA_WATER_ABSORPTION * _SagaUnderwaterDensity * (cameraDepth / sunCosine));
                half3 skyReach = exp(-SAGA_WATER_ABSORPTION * _SagaUnderwaterDensity * cameraDepth);
                // angle between sunlight heading down and light heading back to the eye; looking toward the sun reaches the forward peak the view from above never sees
                float cosScatter = dot(sunInWater, -viewDirection);
                half sunPhase = _SagaUnderwaterPhase > 0.5 ? half(SagaHenyeyGreenstein(cosScatter, SAGA_WATER_SCATTER_ANISOTROPY) / SagaHenyeyGreenstein(0.0, SAGA_WATER_SCATTER_ANISOTROPY)) : 1.0h;
                half3 scatterLight = _SagaUnderwaterSunColor * sunReach * sunPhase + _SagaUnderwaterAmbient * skyReach;

                // Beer-Lambert along the wet path; the same constants the surface uses looking down, so both views agree on how murky the water is
                half3 viewTransmittance = exp(-SAGA_WATER_ABSORPTION * _SagaUnderwaterDensity * pathLength);
                // single-scatter approximation: the water's glow fills in exactly as the scene fades out
                half3 inscatter = _SagaUnderwaterScatterColor.rgb * scatterLight * (1.0h - viewTransmittance);
                half3 attenuation = wetFraction < 1.0 ? viewTransmittance : pointTransmittance;
                return half4(clearColor * attenuation + inscatter, sceneColor.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
