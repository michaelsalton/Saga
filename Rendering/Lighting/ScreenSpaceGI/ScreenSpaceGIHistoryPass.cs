using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // builds mip 1 of HDRP's colour pyramid from this frame's lit opaques; next frame's rays read their radiance from it
    public class ScreenSpaceGIHistoryPass : ScriptableRenderPass
    {
        static readonly int ColorSourceId = Shader.PropertyToID("_SagaColorSource");
        static readonly int ColorDestinationRWId = Shader.PropertyToID("_SagaColorDestinationRW");
        static readonly int ColorSizeId = Shader.PropertyToID("_SagaColorSize");

        ScreenSpaceGIResources resources;
        ScreenSpaceGIHistory history;

        // FindKernel is a string lookup, so it reruns only when the shader asset is swapped
        ComputeShader cachedShader;
        int downsampleKernel;
        int blurHorizontalKernel;
        int blurVerticalKernel;

        public ScreenSpaceGIHistoryPass()
        {
            // the opaque texture is the resolved lit image before transparents, which MSAA colour can't give us directly
            ConfigureInput(ScriptableRenderPassInput.Color);
        }

        public void Setup(ScreenSpaceGIResources sharedResources, ScreenSpaceGIHistory sharedHistory)
        {
            resources = sharedResources;
            history = sharedHistory;
        }

        class PassData
        {
            public ComputeShader shader;
            public int downsampleKernel;
            public int blurHorizontalKernel;
            public int blurVerticalKernel;
            public TextureHandle source;
            public TextureHandle downsampled;
            public TextureHandle blurredHorizontally;
            public TextureHandle destination;
            public Vector4 size;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var cameraData = frameData.Get<UniversalCameraData>();
            if (!ScreenSpaceGIHistory.AppliesTo(cameraData) || history.ColorPyramid == null || resources == null || !resources.IsComplete) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle opaque = resourceData.cameraOpaqueTexture;
            if (!opaque.IsValid()) return;

            int width = history.ColorPyramid.rt.width;
            int height = history.ColorPyramid.rt.height;
            TextureHandle destination = renderGraph.ImportTexture(history.ColorPyramid);

            using (var builder = renderGraph.AddUnsafePass<PassData>("Saga SSGI Color Pyramid", out var passData))
            {
                var intermediate = new TextureDesc(width, height)
                {
                    format = GraphicsFormat.R16G16B16A16_SFloat,
                    enableRandomWrite = true,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    clearBuffer = false,
                };
                ComputeShader shader = resources.ColorPyramid;
                passData.shader = shader;
                if (cachedShader != shader)
                {
                    cachedShader = shader;
                    downsampleKernel = shader.FindKernel("Downsample");
                    blurHorizontalKernel = shader.FindKernel("BlurHorizontal");
                    blurVerticalKernel = shader.FindKernel("BlurVertical");
                }
                passData.downsampleKernel = downsampleKernel;
                passData.blurHorizontalKernel = blurHorizontalKernel;
                passData.blurVerticalKernel = blurVerticalKernel;
                passData.source = opaque;
                intermediate.name = "_SagaColorPyramidDownsampled";
                passData.downsampled = builder.CreateTransientTexture(intermediate);
                intermediate.name = "_SagaColorPyramidBlurX";
                passData.blurredHorizontally = builder.CreateTransientTexture(intermediate);
                passData.destination = destination;
                passData.size = new Vector4(width, height, 1f / width, 1f / height);

                builder.UseTexture(opaque);
                builder.UseTexture(destination, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    ComputeShader shader = data.shader;
                    int groupsX = ((int)data.size.x + 7) / 8;
                    int groupsY = ((int)data.size.y + 7) / 8;
                    cmd.SetComputeVectorParam(shader, ColorSizeId, data.size);

                    cmd.SetComputeTextureParam(shader, data.downsampleKernel, ColorSourceId, data.source);
                    cmd.SetComputeTextureParam(shader, data.downsampleKernel, ColorDestinationRWId, data.downsampled);
                    cmd.DispatchCompute(shader, data.downsampleKernel, groupsX, groupsY, 1);

                    cmd.SetComputeTextureParam(shader, data.blurHorizontalKernel, ColorSourceId, data.downsampled);
                    cmd.SetComputeTextureParam(shader, data.blurHorizontalKernel, ColorDestinationRWId, data.blurredHorizontally);
                    cmd.DispatchCompute(shader, data.blurHorizontalKernel, groupsX, groupsY, 1);

                    cmd.SetComputeTextureParam(shader, data.blurVerticalKernel, ColorSourceId, data.blurredHorizontally);
                    cmd.SetComputeTextureParam(shader, data.blurVerticalKernel, ColorDestinationRWId, data.destination);
                    cmd.DispatchCompute(shader, data.blurVerticalKernel, groupsX, groupsY, 1);

                    // transparents aren't in the depth buffer the GI was traced against, so they keep probe lighting
                    cmd.SetKeyword(ScreenSpaceGITracePass.ScreenSpaceGIKeyword, false);
                });
            }

            history.ColorPyramidValid = true;
        }
    }
}
