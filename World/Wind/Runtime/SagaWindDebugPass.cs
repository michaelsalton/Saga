using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.World
{
    // paints the gust field over every surface in view, from world positions rebuilt out of the depth buffer
    public class SagaWindDebugPass : ScriptableRenderPass
    {
        static readonly int ViewId = Shader.PropertyToID("_SagaWindView");
        static readonly int CellSizeId = Shader.PropertyToID("_SagaWindViewCellSize");
        static readonly int OpacityId = Shader.PropertyToID("_SagaWindViewOpacity");

        Material material;

        class PassData
        {
            public Material material;
        }

        public SagaWindDebugPass()
        {
            // after post, so tonemapping and grading can't shift the ramp's colours
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            // requesting depth is what makes URP produce _CameraDepthTexture for the camera
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public bool Setup(SagaWindDebugView view, float cellSize, float opacity)
        {
            if (material == null)
            {
                Shader shader = Shader.Find("Hidden/Saga/WindView");
                if (shader == null)
                {
                    Debug.LogError("[SagaWind] Hidden/Saga/WindView shader not found");
                    return false;
                }
                material = CoreUtils.CreateEngineMaterial(shader);
            }

            material.SetInteger(ViewId, (int)view);
            material.SetFloat(CellSizeId, cellSize);
            material.SetFloat(OpacityId, opacity);
            return true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.cameraDepthTexture.IsValid()) return;

            using var builder = renderGraph.AddRasterRenderPass<PassData>("Saga Wind View", out PassData passData);
            passData.material = material;
            builder.UseTexture(resourceData.cameraDepthTexture);
            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
            {
                Blitter.BlitTexture(context.cmd, new Vector4(1f, 1f, 0f, 0f), data.material, 0);
            });
        }

        public void Dispose()
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
