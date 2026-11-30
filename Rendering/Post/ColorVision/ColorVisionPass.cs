using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    public class ColorVisionPass : ScriptableRenderPass
    {
        static readonly int ModeId = Shader.PropertyToID("_ColorVisionMode");
        static readonly int StrengthId = Shader.PropertyToID("_ColorVisionStrength");

        Material material;

        public ColorVisionPass()
        {
            // after tonemapping and grading, so it corrects the colours the player actually sees, the way glasses or a monitor filter would
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            // keeps camera color in an intermediate texture past post-processing, since the backbuffer can't be sampled
            requiresIntermediateTexture = true;
        }

        public void Setup(Material colorVisionMaterial) => material = colorVisionMaterial;

        class PassData
        {
            public TextureHandle source;
            public Material material;
            public float mode;
            public float strength;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null || ColorVision.Mode == ColorVisionMode.Off) return;

            var cameraData = frameData.Get<UniversalCameraData>();
            // scene and preview cameras stay true to the authored colours while editing
            if (cameraData.cameraType != CameraType.Game) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer) return;

            TextureHandle source = resourceData.activeColorTexture;
            TextureDesc description = renderGraph.GetTextureDesc(source);
            description.name = "_SagaColorVision";
            description.clearBuffer = false;
            description.msaaSamples = MSAASamples.None;
            TextureHandle destination = renderGraph.CreateTexture(description);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Saga Color Vision", out var passData))
            {
                passData.source = source;
                passData.material = material;
                passData.mode = (float)ColorVision.Mode;
                passData.strength = Mathf.Clamp01(ColorVision.Strength);
                builder.UseTexture(source, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc<PassData>(Execute);
            }

            // later passes and URP's final blit read the corrected copy
            resourceData.cameraColor = destination;
        }

        static void Execute(PassData data, RasterGraphContext context)
        {
            // set at execute time, beside the draw, like the backdrop blur's values
            context.cmd.SetGlobalFloat(ModeId, data.mode);
            context.cmd.SetGlobalFloat(StrengthId, data.strength);
            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, 0);
        }
    }
}
