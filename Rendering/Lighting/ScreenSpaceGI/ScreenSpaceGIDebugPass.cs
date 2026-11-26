using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    public class ScreenSpaceGIDebugPass : ScriptableRenderPass
    {
        static readonly int DebugViewId = Shader.PropertyToID("_SagaDebugView");
        static readonly int DebugExposureId = Shader.PropertyToID("_SagaDebugExposure");
        const int DebugShaderPass = 0;

        Material material;
        ScreenSpaceGIHistory history;
        ScreenSpaceGISettings settings;
        bool warnedBackBuffer;

        public ScreenSpaceGIDebugPass()
        {
            // keeps camera colour in an intermediate texture past post-processing, since the backbuffer can't be drawn into here
            requiresIntermediateTexture = true;
        }

        public void Setup(Material debugMaterial, ScreenSpaceGIHistory sharedHistory, ScreenSpaceGISettings debugSettings)
        {
            material = debugMaterial;
            history = sharedHistory;
            settings = debugSettings;
        }

        class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (!frameData.Contains<ScreenSpaceGIFrameData>()) return;
            var giFrameData = frameData.Get<ScreenSpaceGIFrameData>();

            TextureHandle source;
            switch (settings.DebugView)
            {
                case ScreenSpaceGIDebugView.ColorPyramid:
                    if (history.ColorPyramid == null) return;
                    source = renderGraph.ImportTexture(history.ColorPyramid);
                    break;
                case ScreenSpaceGIDebugView.Raw:
                    source = giFrameData.Raw;
                    break;
                default:
                    source = giFrameData.Irradiance;
                    break;
            }
            if (!source.IsValid()) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer)
            {
                if (!warnedBackBuffer)
                {
                    Debug.LogWarning("[ScreenSpaceGIDebugPass] Camera color is already the backbuffer; debug view skipped.");
                    warnedBackBuffer = true;
                }
                return;
            }

            material.SetInteger(DebugViewId, (int)settings.DebugView);
            material.SetFloat(DebugExposureId, settings.DebugExposure);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Saga SSGI Debug", out var passData))
            {
                passData.source = source;
                passData.material = material;
                builder.UseTexture(source);
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, DebugShaderPass);
                });
            }
        }
    }
}
