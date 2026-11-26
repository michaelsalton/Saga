using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    public enum ScreenSpaceGIDebugView
    {
        Off = 0,
        // the final denoised GI colour, scaled by Debug Exposure
        Irradiance = 1,
        // share of the hemisphere covered by on-screen hits after denoising: white is all, black is none
        HitFraction = 2,
        // last frame's half-res blurred lit image the rays read from
        ColorPyramid = 3,
        // the one-ray-per-pixel result before either denoiser, scaled by Debug Exposure
        Raw = 4,
    }

    // names and defaults follow HDRP's GlobalIllumination volume component
    [Serializable]
    public class ScreenSpaceGISettings
    {
        // Hi-Z iterations per ray; each one either crosses a cell or changes mip, so long rays across empty space stay cheap
        [Min(0)] public int MaxRaySteps = 32;
        // how far behind its depth-buffer value a surface is assumed to extend, as a fraction of its distance
        [Range(0f, 0.5f)] public float DepthBufferThickness = 0.1f;
        public bool Denoise = true;
        // scales the world-space radius of the bilateral filter
        [Range(0.001f, 1f)] public float DenoiserRadius = 0.6f;
        // a second temporal + bilateral round at half the radius
        public bool SecondDenoiserPass = true;
        // replaces the final image with one stage of the effect
        public ScreenSpaceGIDebugView DebugView;
        // multiplies the Irradiance and Raw views so faint bounce light is visible
        [Range(1f, 64f)] public float DebugExposure = 1f;
    }

    // state that has to survive from one frame to the next
    public class ScreenSpaceGIHistory
    {
        public const int PointDistributionCount = 64;

        // half-res Gaussian mip of the lit opaques, written before transparents and read by next frame's rays
        public RTHandle ColorPyramid;
        // raw device depth and normals of the frame that produced the histories below
        public RTHandle Depth;
        public RTHandle Normals;
        // temporal accumulation for the first and second denoiser rounds; sample count is kept apart because alpha already holds the hit share
        public RTHandle SignalHighFrequency;
        public RTHandle SampleCountHighFrequency;
        public RTHandle SignalLowFrequency;
        public RTHandle SampleCountLowFrequency;
        public GraphicsBuffer PointDistribution;

        public Matrix4x4 PreviousViewProjection = Matrix4x4.identity;
        // false until a colour pyramid exists at the current size
        public bool ColorPyramidValid;
        // false until depth, normals and accumulation hold one frame at the current size
        public bool HistoryValid;

        public static bool AppliesTo(UniversalCameraData cameraData)
        {
            // one set of histories, so only the main game camera; scene view and overlays would overwrite it
            return cameraData.cameraType == CameraType.Game && cameraData.renderType == CameraRenderType.Base;
        }

        public static Matrix4x4 ViewProjection(UniversalCameraData cameraData)
        {
            // renderIntoTexture: these passes draw into intermediate textures, whose Y flip the shader's NDC helpers undo
            Matrix4x4 projection = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true);
            return projection * cameraData.GetViewMatrix();
        }

        static RenderTextureDescriptor StorageDescriptor(int width, int height, GraphicsFormat format)
        {
            var descriptor = new RenderTextureDescriptor(width, height, format, GraphicsFormat.None);
            // compute kernels write these directly
            descriptor.enableRandomWrite = true;
            return descriptor;
        }

        public void Allocate(int width, int height)
        {
            var pyramidDescriptor = StorageDescriptor(Mathf.Max(1, width >> 1), Mathf.Max(1, height >> 1), GraphicsFormat.R16G16B16A16_SFloat);
            if (RenderingUtils.ReAllocateHandleIfNeeded(ref ColorPyramid, pyramidDescriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_SagaColorPyramid"))
                ColorPyramidValid = false;

            bool resized = false;
            resized |= RenderingUtils.ReAllocateHandleIfNeeded(ref Depth, StorageDescriptor(width, height, GraphicsFormat.R32_SFloat), FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_SagaHistoryDepth");
            resized |= RenderingUtils.ReAllocateHandleIfNeeded(ref Normals, StorageDescriptor(width, height, GraphicsFormat.R8G8B8A8_SNorm), FilterMode.Point, TextureWrapMode.Clamp, name: "_SagaHistoryNormals");
            var signalDescriptor = StorageDescriptor(width, height, GraphicsFormat.R16G16B16A16_SFloat);
            var sampleCountDescriptor = StorageDescriptor(width, height, GraphicsFormat.R16_SFloat);
            resized |= RenderingUtils.ReAllocateHandleIfNeeded(ref SignalHighFrequency, signalDescriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_SagaSSGIHistoryHF");
            resized |= RenderingUtils.ReAllocateHandleIfNeeded(ref SampleCountHighFrequency, sampleCountDescriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_SagaSSGISampleCountHF");
            resized |= RenderingUtils.ReAllocateHandleIfNeeded(ref SignalLowFrequency, signalDescriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_SagaSSGIHistoryLF");
            resized |= RenderingUtils.ReAllocateHandleIfNeeded(ref SampleCountLowFrequency, sampleCountDescriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_SagaSSGISampleCountLF");
            if (resized)
                HistoryValid = false;

            if (PointDistribution == null)
                PointDistribution = new GraphicsBuffer(GraphicsBuffer.Target.Structured, PointDistributionCount, 2 * sizeof(float));
        }

        public void Release()
        {
            ColorPyramid?.Release();
            Depth?.Release();
            Normals?.Release();
            SignalHighFrequency?.Release();
            SampleCountHighFrequency?.Release();
            SignalLowFrequency?.Release();
            SampleCountLowFrequency?.Release();
            ColorPyramid = Depth = Normals = null;
            SignalHighFrequency = SampleCountHighFrequency = SignalLowFrequency = SampleCountLowFrequency = null;
            PointDistribution?.Release();
            PointDistribution = null;
            ColorPyramidValid = false;
            HistoryValid = false;
        }
    }
}
