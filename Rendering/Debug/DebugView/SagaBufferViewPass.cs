using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // draws one of the camera's screen-space buffers over the final image
    public class SagaBufferViewPass : ScriptableRenderPass
    {
        static readonly int ViewId = Shader.PropertyToID("_SagaBufferView");
        static readonly int DepthRangeId = Shader.PropertyToID("_SagaBufferViewDepthRange");

        Material material;
        SagaBufferDebugView view;

        class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        public SagaBufferViewPass()
        {
            // after post, so tonemapping and grading can't remap the values being inspected
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        }

        public bool Setup(SagaBufferDebugView bufferView, float depthRange)
        {
            if (material == null)
            {
                Shader shader = Shader.Find("Hidden/Saga/BufferView");
                if (shader == null)
                {
                    Debug.LogError("[SagaDebugView] Hidden/Saga/BufferView shader not found");
                    return false;
                }
                material = CoreUtils.CreateEngineMaterial(shader);
            }

            view = bufferView;
            material.SetInteger(ViewId, (int)bufferView);
            material.SetFloat(DepthRangeId, depthRange);

            // requesting an input is what makes URP produce it: normals need the DepthNormals prepass, motion the motion-vector pass
            ConfigureInput(bufferView switch
            {
                SagaBufferDebugView.Depth => ScriptableRenderPassInput.Depth,
                SagaBufferDebugView.Normals => ScriptableRenderPassInput.Normal,
                SagaBufferDebugView.MotionVectors => ScriptableRenderPassInput.Motion,
                _ => ScriptableRenderPassInput.None,
            });
            return true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle source = view switch
            {
                SagaBufferDebugView.Depth => resourceData.cameraDepthTexture,
                SagaBufferDebugView.Normals => resourceData.cameraNormalsTexture,
                SagaBufferDebugView.MotionVectors => resourceData.motionVectorColor,
                SagaBufferDebugView.AmbientOcclusion => resourceData.ssaoTexture,
                _ => TextureHandle.nullHandle,
            };
            // a buffer nothing produced this frame, like SSAO on a renderer without the SSAO feature, leaves the image untouched
            if (!source.IsValid()) return;

            using var builder = renderGraph.AddRasterRenderPass<PassData>("Saga Buffer View", out PassData passData);
            passData.source = source;
            passData.material = material;
            builder.UseTexture(source);
            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
            {
                Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, 0);
            });
        }

        public void Dispose()
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
