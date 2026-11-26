using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.World
{
    public class UnderwaterPass : ScriptableRenderPass
    {
        static readonly int HeightId = Shader.PropertyToID("_SagaUnderwaterHeight");
        static readonly int DensityId = Shader.PropertyToID("_SagaUnderwaterDensity");
        static readonly int ScatterColorId = Shader.PropertyToID("_SagaUnderwaterScatterColor");
        static readonly int PhaseId = Shader.PropertyToID("_SagaUnderwaterPhase");
        static readonly int AmbientId = Shader.PropertyToID("_SagaUnderwaterAmbient");
        static readonly int SunColorId = Shader.PropertyToID("_SagaUnderwaterSunColor");
        static readonly int SunDirectionId = Shader.PropertyToID("_SagaUnderwaterSunDirection");

        static readonly int WaterAbsorptionDensityId = Shader.PropertyToID("_AbsorptionDensity");
        static readonly int WaterScatterColorId = Shader.PropertyToID("_ScatterColor");
        const string WaterPhaseOffKeyword = "_SCATTER_PHASE_OFF";

        static readonly Vector3[] UpDirection = { Vector3.up };
        static readonly Color[] AmbientResult = new Color[1];

        Material material;

        public UnderwaterPass()
        {
            // keeps camera color in an intermediate texture, since the backbuffer can't be sampled
            requiresIntermediateTexture = true;
        }

        public void Setup(Material underwaterMaterial)
        {
            material = underwaterMaterial;
        }

        class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        // lowest corner of the near plane: the shader tests per pixel, but if no corner is wet then no pixel is
        static float NearPlaneLowestY(Camera camera)
        {
            float lowest = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                var viewportCorner = new Vector3(i & 1, i >> 1, camera.nearClipPlane);
                lowest = Mathf.Min(lowest, camera.ViewportToWorldPoint(viewportCorner).y);
            }
            return lowest;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null) return;

            var cameraData = frameData.Get<UniversalCameraData>();
            Camera camera = cameraData.camera;
            // material previews and reflection probes would each pay for a full-screen pass
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;

            SagaWaterBody body = SagaWaterBody.Above(camera.transform.position);
            if (body == null || body.SurfaceMaterial == null) return;
            if (NearPlaneLowestY(camera) >= body.SurfaceHeight) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer || !resourceData.cameraDepthTexture.IsValid()) return;

            Material water = body.SurfaceMaterial;
            material.SetFloat(HeightId, body.SurfaceHeight);
            material.SetFloat(DensityId, water.GetFloat(WaterAbsorptionDensityId));
            // SetColor, not SetVector: both ends then go through the same gamma-to-linear conversion the water material's own colour gets
            material.SetColor(ScatterColorId, water.GetColor(WaterScatterColorId));
            material.SetFloat(PhaseId, water.IsKeywordEnabled(WaterPhaseOffKeyword) ? 0f : 1f);

            // the ambient probe seen from straight up, matching the SampleSH(up) the surface uses for its in-scatter
            RenderSettings.ambientProbe.Evaluate(UpDirection, AmbientResult);
            material.SetVector(AmbientId, AmbientResult[0]);

            var lightData = frameData.Get<UniversalLightData>();
            Vector4 sunColor = Vector4.zero;
            Vector4 sunDirection = Vector3.up;
            if (lightData.mainLightIndex >= 0)
            {
                VisibleLight sun = lightData.visibleLights[lightData.mainLightIndex];
                // finalColor is what URP sends as _MainLightColor: intensity and colour temperature applied, already linear
                sunColor = sun.finalColor;
                // a light shines down its local Z, so toward the sun is minus that
                sunDirection = -sun.localToWorldMatrix.GetColumn(2);
            }
            material.SetVector(SunColorId, sunColor);
            material.SetVector(SunDirectionId, sunDirection);

            TextureHandle source = resourceData.activeColorTexture;
            TextureDesc description = renderGraph.GetTextureDesc(source);
            description.name = "_SagaUnderwater";
            description.clearBuffer = false;
            description.msaaSamples = MSAASamples.None;
            TextureHandle destination = renderGraph.CreateTexture(description);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Saga Underwater", out var passData))
            {
                passData.source = source;
                passData.material = material;

                builder.UseTexture(source, AccessFlags.Read);
                // read through the _CameraDepthTexture global; declaring it orders this pass after the depth copy
                builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0);
                // Blitter sets _BlitTexture / _BlitScaleBias
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc<PassData>(Execute);
            }

            // post-processing and URP's final blit read the underwater copy
            resourceData.cameraColor = destination;
        }

        static void Execute(PassData data, RasterGraphContext context)
        {
            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, 0);
        }
    }
}
