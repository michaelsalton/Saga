using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // values must match the SAGA_SURFACE_DEBUG_ defines in StandardLighting.hlsl
    public enum SagaSurfaceDebugView
    {
        Off = 0,
        Albedo = 1,
        Normal = 2,
        Roughness = 3,
        Metallic = 4,
        AmbientOcclusion = 5,
        DirectDiffuse = 6,
        DirectSpecular = 7,
        IndirectDiffuse = 8,
        IndirectSpecular = 9,
    }

    // values must match the SAGA_BUFFER_DEBUG_ defines in SagaBufferView.shader
    public enum SagaBufferDebugView
    {
        Off = 0,
        Depth = 1,
        Normals = 2,
        MotionVectors = 3,
        AmbientOcclusion = 4,
    }

    // scene-independent debug views: surface views are a global every Saga/Standard-based shader reads, buffer views a pass added to every camera
    public static class SagaDebugView
    {
        static readonly int SurfaceDebugId = Shader.PropertyToID("_SagaSurfaceDebug");

        static SagaBufferViewPass bufferPass;
        static bool subscribed;

        public static SagaSurfaceDebugView SurfaceView { get; private set; }
        public static SagaBufferDebugView BufferView { get; private set; }

        public static void Set(SagaSurfaceDebugView surfaceView, SagaBufferDebugView bufferView, float depthRange)
        {
            SurfaceView = surfaceView;
            Shader.SetGlobalInteger(SurfaceDebugId, (int)surfaceView);

            BufferView = bufferView;
            if (bufferView == SagaBufferDebugView.Off)
            {
                StopBufferView();
                return;
            }

            bufferPass ??= new SagaBufferViewPass();
            if (!bufferPass.Setup(bufferView, depthRange))
            {
                StopBufferView();
                return;
            }

            if (subscribed) return;
            RenderPipelineManager.beginCameraRendering += EnqueueBufferPass;
            subscribed = true;
        }

        public static void Clear() => Set(SagaSurfaceDebugView.Off, SagaBufferDebugView.Off, 1f);

        static void StopBufferView()
        {
            if (subscribed) RenderPipelineManager.beginCameraRendering -= EnqueueBufferPass;
            subscribed = false;
            bufferPass?.Dispose();
            bufferPass = null;
        }

        // URP empties each renderer's pass queue every frame, so the pass is re-added for every camera every frame
        static void EnqueueBufferPass(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;

            ScriptableRenderer renderer = RendererFor(camera);
            if (renderer != null) renderer.EnqueuePass(bufferPass);
        }

        static ScriptableRenderer RendererFor(Camera camera)
        {
            // URP draws the scene view with the pipeline's default renderer whatever the camera's own data says
            if (camera.cameraType != CameraType.SceneView && camera.TryGetComponent(out UniversalAdditionalCameraData cameraData))
            {
                // an overlay camera draws over its base, which already shows the buffer
                if (cameraData.renderType == CameraRenderType.Overlay) return null;
                return cameraData.scriptableRenderer;
            }

            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline) return null;
            return pipeline.scriptableRenderer;
        }
    }
}
