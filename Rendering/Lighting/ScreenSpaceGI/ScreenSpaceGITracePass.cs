using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // hands this frame's GI stages from the SSGI chain to the debug pass within one render graph
    public class ScreenSpaceGIFrameData : ContextItem
    {
        public TextureHandle Irradiance;
        public TextureHandle Raw;

        public override void Reset()
        {
            Irradiance = TextureHandle.nullHandle;
            Raw = TextureHandle.nullHandle;
        }
    }

    // values every SSGI kernel reads, pushed per dispatch because compute shaders don't see URP's camera globals reliably
    struct ScreenSpaceGIConstants
    {
        static readonly int ViewProjectionId = Shader.PropertyToID("_SagaViewProjection");
        static readonly int InverseViewProjectionId = Shader.PropertyToID("_SagaInverseViewProjection");
        static readonly int PreviousInverseViewProjectionId = Shader.PropertyToID("_SagaPreviousInverseViewProjection");
        static readonly int ScreenSizeId = Shader.PropertyToID("_SagaScreenSize");
        static readonly int ZBufferParamsId = Shader.PropertyToID("_SagaZBufferParams");
        static readonly int CameraPositionId = Shader.PropertyToID("_SagaCameraPosition");

        public Matrix4x4 ViewProjection;
        public Matrix4x4 InverseViewProjection;
        public Matrix4x4 PreviousInverseViewProjection;
        public Vector4 ScreenSize;
        public Vector4 ZBufferParams;
        public Vector4 CameraPosition;
        public int Width;
        public int Height;

        public void Push(CommandBuffer cmd, ComputeShader shader)
        {
            cmd.SetComputeMatrixParam(shader, ViewProjectionId, ViewProjection);
            cmd.SetComputeMatrixParam(shader, InverseViewProjectionId, InverseViewProjection);
            cmd.SetComputeMatrixParam(shader, PreviousInverseViewProjectionId, PreviousInverseViewProjection);
            cmd.SetComputeVectorParam(shader, ScreenSizeId, ScreenSize);
            cmd.SetComputeVectorParam(shader, ZBufferParamsId, ZBufferParams);
            cmd.SetComputeVectorParam(shader, CameraPositionId, CameraPosition);
        }

        // 8x8 thread groups covering the screen
        public int GroupsX => (Width + 7) / 8;
        public int GroupsY => (Height + 7) / 8;
    }

    // HDRP's SSGI chain: depth pyramid, trace, reproject, then temporal + bilateral denoising, run before opaques shade
    public class ScreenSpaceGITracePass : ScriptableRenderPass
    {
        public static readonly GlobalKeyword ScreenSpaceGIKeyword = GlobalKeyword.Create("_SAGA_SSGI");

        // HDRP's ray marcher clamps to mip 6
        const int PyramidMipCount = 7;

        static readonly int GITextureId = Shader.PropertyToID("_SagaSSGITexture");
        static readonly int SourceDepthId = Shader.PropertyToID("_SagaSourceDepth");
        static readonly int DepthPyramidRWId = Shader.PropertyToID("_SagaDepthPyramidRW");
        static readonly int SourceOffsetAndLimitId = Shader.PropertyToID("_SagaSourceOffsetAndLimit");
        static readonly int DestinationOffsetAndSizeId = Shader.PropertyToID("_SagaDestinationOffsetAndSize");
        static readonly int DepthPyramidId = Shader.PropertyToID("_SagaDepthPyramid");
        static readonly int DepthPyramidMipOffsetsId = Shader.PropertyToID("_SagaDepthPyramidMipOffsets");
        static readonly int NormalsId = Shader.PropertyToID("_SagaNormals");
        static readonly int DepthId = Shader.PropertyToID("_SagaDepth");
        static readonly int MotionVectorsId = Shader.PropertyToID("_SagaMotionVectors");
        static readonly int OwenScrambledId = Shader.PropertyToID("_SagaOwenScrambledTexture");
        static readonly int ScramblingTileId = Shader.PropertyToID("_SagaScramblingTile");
        static readonly int RankingTileId = Shader.PropertyToID("_SagaRankingTile");
        static readonly int RayStepsId = Shader.PropertyToID("_SagaRaySteps");
        static readonly int ThicknessScaleId = Shader.PropertyToID("_SagaThicknessScale");
        static readonly int ThicknessBiasId = Shader.PropertyToID("_SagaThicknessBias");
        static readonly int FrameIndexId = Shader.PropertyToID("_SagaFrameIndex");
        static readonly int HitPointsRWId = Shader.PropertyToID("_SagaHitPointsRW");
        static readonly int HitPointsId = Shader.PropertyToID("_SagaHitPoints");
        static readonly int HistoryDepthId = Shader.PropertyToID("_SagaHistoryDepth");
        static readonly int HistoryNormalsId = Shader.PropertyToID("_SagaHistoryNormals");
        static readonly int ColorPyramidId = Shader.PropertyToID("_SagaColorPyramid");
        static readonly int ColorPyramidValidId = Shader.PropertyToID("_SagaColorPyramidValid");
        static readonly int IndirectDiffuseRWId = Shader.PropertyToID("_SagaIndirectDiffuseRW");
        static readonly int PixelSpreadAngleTangentId = Shader.PropertyToID("_SagaPixelSpreadAngleTangent");
        static readonly int HistoryValidityId = Shader.PropertyToID("_SagaHistoryValidity");
        static readonly int ValidationRWId = Shader.PropertyToID("_SagaValidationRW");
        static readonly int ValidationId = Shader.PropertyToID("_SagaValidation");
        static readonly int DenoiseInputId = Shader.PropertyToID("_SagaDenoiseInput");
        static readonly int HistorySignalId = Shader.PropertyToID("_SagaHistorySignal");
        static readonly int HistorySampleCountId = Shader.PropertyToID("_SagaHistorySampleCount");
        static readonly int AccumulationRWId = Shader.PropertyToID("_SagaAccumulationRW");
        static readonly int AccumulationSampleCountRWId = Shader.PropertyToID("_SagaAccumulationSampleCountRW");
        static readonly int CopySignalId = Shader.PropertyToID("_SagaCopySignal");
        static readonly int CopySampleCountId = Shader.PropertyToID("_SagaCopySampleCount");
        static readonly int HistorySignalRWId = Shader.PropertyToID("_SagaHistorySignalRW");
        static readonly int HistorySampleCountRWId = Shader.PropertyToID("_SagaHistorySampleCountRW");
        static readonly int HistoryDepthRWId = Shader.PropertyToID("_SagaHistoryDepthRW");
        static readonly int HistoryNormalsRWId = Shader.PropertyToID("_SagaHistoryNormalsRW");
        static readonly int PointDistributionRWId = Shader.PropertyToID("_SagaPointDistributionRW");
        static readonly int PointDistributionId = Shader.PropertyToID("_SagaPointDistribution");
        static readonly int DenoiseOutputRWId = Shader.PropertyToID("_SagaDenoiseOutputRW");
        static readonly int DenoiserFilterRadiusId = Shader.PropertyToID("_SagaDenoiserFilterRadius");
        static readonly int JitterFramePeriodId = Shader.PropertyToID("_SagaJitterFramePeriod");

        ScreenSpaceGIResources resources;
        ScreenSpaceGIHistory history;
        ScreenSpaceGISettings settings;

        readonly Vector2Int[] mipSizes = new Vector2Int[PyramidMipCount];
        readonly Vector2Int[] mipOffsets = new Vector2Int[PyramidMipCount];
        readonly Vector4[] mipOffsetVectors = new Vector4[PyramidMipCount];

        // FindKernel is a string lookup, so it reruns only when a shader asset is swapped
        ComputeShader cachedDepthPyramid;
        ComputeShader cachedScreenSpaceGI;
        ComputeShader cachedTemporalFilter;
        ComputeShader cachedDiffuseDenoiser;
        int copyDepthKernel;
        int downsampleDepthKernel;
        int traceKernel;
        int reprojectKernel;
        int validateHistoryKernel;
        int temporalAccumulationKernel;
        int copyHistoryKernel;
        int copyDepthNormalsKernel;
        int pointDistributionKernel;
        int bilateralFilterKernel;

        public ScreenSpaceGITracePass()
        {
            // forces the depth-normals prepass, and makes URP render motion vectors right after it
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal | ScriptableRenderPassInput.Motion);
        }

        public void Setup(ScreenSpaceGIResources sharedResources, ScreenSpaceGIHistory sharedHistory, ScreenSpaceGISettings traceSettings)
        {
            resources = sharedResources;
            history = sharedHistory;
            settings = traceSettings;
        }

        void CacheKernels()
        {
            if (cachedDepthPyramid != resources.DepthPyramid)
            {
                cachedDepthPyramid = resources.DepthPyramid;
                copyDepthKernel = cachedDepthPyramid.FindKernel("CopyDepth");
                downsampleDepthKernel = cachedDepthPyramid.FindKernel("Downsample");
            }
            if (cachedScreenSpaceGI != resources.ScreenSpaceGI)
            {
                cachedScreenSpaceGI = resources.ScreenSpaceGI;
                traceKernel = cachedScreenSpaceGI.FindKernel("Trace");
                reprojectKernel = cachedScreenSpaceGI.FindKernel("Reproject");
            }
            if (cachedTemporalFilter != resources.TemporalFilter)
            {
                cachedTemporalFilter = resources.TemporalFilter;
                validateHistoryKernel = cachedTemporalFilter.FindKernel("ValidateHistory");
                temporalAccumulationKernel = cachedTemporalFilter.FindKernel("TemporalAccumulation");
                copyHistoryKernel = cachedTemporalFilter.FindKernel("CopyHistory");
                copyDepthNormalsKernel = cachedTemporalFilter.FindKernel("CopyDepthNormals");
            }
            if (cachedDiffuseDenoiser != resources.DiffuseDenoiser)
            {
                cachedDiffuseDenoiser = resources.DiffuseDenoiser;
                pointDistributionKernel = cachedDiffuseDenoiser.FindKernel("GeneratePointDistribution");
                bilateralFilterKernel = cachedDiffuseDenoiser.FindKernel("BilateralFilter");
            }
        }

        // mips round up so a pixel coordinate shifted right by the mip level always lands inside; mip 1 sits under mip 0, the rest in a row beside it
        Vector2Int LayoutDepthPyramid(int width, int height)
        {
            mipSizes[0] = new Vector2Int(width, height);
            mipOffsets[0] = Vector2Int.zero;
            int rowX = 0;
            for (int i = 1; i < PyramidMipCount; i++)
            {
                mipSizes[i] = new Vector2Int((mipSizes[i - 1].x + 1) >> 1, (mipSizes[i - 1].y + 1) >> 1);
                mipOffsets[i] = new Vector2Int(rowX, height);
                rowX += mipSizes[i].x;
            }
            for (int i = 0; i < PyramidMipCount; i++)
                mipOffsetVectors[i] = new Vector4(mipOffsets[i].x, mipOffsets[i].y, 0f, 0f);
            return new Vector2Int(Mathf.Max(width, rowX), height + mipSizes[1].y);
        }

        static Vector4 ZBufferParams(Camera camera)
        {
            float near = camera.nearClipPlane;
            float far = camera.farClipPlane;
            // matches Unity's _ZBufferParams, so LinearEyeDepth and Linear01Depth agree with URP's
            if (SystemInfo.usesReversedZBuffer)
            {
                float reversedX = -1f + far / near;
                return new Vector4(reversedX, 1f, reversedX / far, 1f / far);
            }
            float forwardX = 1f - far / near;
            float forwardY = far / near;
            return new Vector4(forwardX, forwardY, forwardX / far, forwardY / far);
        }

        static TextureDesc StorageDesc(int width, int height, GraphicsFormat format, string name)
        {
            return new TextureDesc(width, height)
            {
                name = name,
                format = format,
                enableRandomWrite = true,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                clearBuffer = false,
            };
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var cameraData = frameData.Get<UniversalCameraData>();
            if (!ScreenSpaceGIHistory.AppliesTo(cameraData) || resources == null || !resources.IsComplete) return;
            CacheKernels();

            var resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle depth = resourceData.cameraDepthTexture;
            TextureHandle normals = resourceData.cameraNormalsTexture;
            TextureHandle motionVectors = resourceData.motionVectorColor;
            if (!depth.IsValid() || !normals.IsValid() || !motionVectors.IsValid()) return;

            RenderTextureDescriptor target = cameraData.cameraTargetDescriptor;
            int width = target.width;
            int height = target.height;
            // allocated before any pass imports them, so a resize can't free a texture a recorded pass still points at
            history.Allocate(width, height);

            Camera camera = cameraData.camera;
            Matrix4x4 viewProjection = ScreenSpaceGIHistory.ViewProjection(cameraData);
            var constants = new ScreenSpaceGIConstants
            {
                ViewProjection = viewProjection,
                InverseViewProjection = viewProjection.inverse,
                PreviousInverseViewProjection = history.PreviousViewProjection.inverse,
                ScreenSize = new Vector4(width, height, 1f / width, 1f / height),
                ZBufferParams = ZBufferParams(camera),
                CameraPosition = camera.transform.position,
                Width = width,
                Height = height,
            };
            // angle one pixel subtends, so filters can size themselves in pixel footprints
            float pixelSpreadAngleTangent = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) * 2f / Mathf.Min(width, height);
            float historyValidity = history.HistoryValid ? 1f : 0f;

            TextureHandle historyDepth = renderGraph.ImportTexture(history.Depth);
            TextureHandle historyNormals = renderGraph.ImportTexture(history.Normals);
            TextureHandle colorPyramid = renderGraph.ImportTexture(history.ColorPyramid);

            TextureHandle depthPyramid = AddDepthPyramidPass(renderGraph, depth, constants);
            TextureHandle raw = AddTracePass(renderGraph, cameraData, depthPyramid, normals, motionVectors, historyDepth, colorPyramid, constants);

            TextureHandle result = raw;
            if (settings.Denoise)
            {
                TextureHandle validation = AddValidationPass(renderGraph, depth, normals, motionVectors, historyDepth, historyNormals, constants, pixelSpreadAngleTangent, historyValidity);

                TextureHandle signalHighFrequency = renderGraph.ImportTexture(history.SignalHighFrequency);
                TextureHandle sampleCountHighFrequency = renderGraph.ImportTexture(history.SampleCountHighFrequency);
                TextureHandle accumulated = AddTemporalPass(renderGraph, "Saga SSGI Temporal", raw, signalHighFrequency, sampleCountHighFrequency, depth, motionVectors, validation, constants, historyValidity);
                // jittered: cycles through four 16-tap sets so the temporal pass averages away the tap pattern
                int jitterPeriod = (Time.frameCount % 8) % 4;
                result = AddBilateralPass(renderGraph, "Saga SSGI Bilateral", accumulated, depth, normals, constants, pixelSpreadAngleTangent, settings.DenoiserRadius, jitterPeriod);

                if (settings.SecondDenoiserPass)
                {
                    TextureHandle signalLowFrequency = renderGraph.ImportTexture(history.SignalLowFrequency);
                    TextureHandle sampleCountLowFrequency = renderGraph.ImportTexture(history.SampleCountLowFrequency);
                    accumulated = AddTemporalPass(renderGraph, "Saga SSGI Temporal 2", result, signalLowFrequency, sampleCountLowFrequency, depth, motionVectors, validation, constants, historyValidity);
                    result = AddBilateralPass(renderGraph, "Saga SSGI Bilateral 2", accumulated, depth, normals, constants, pixelSpreadAngleTangent, settings.DenoiserRadius * 0.5f, -1);
                }
            }

            AddPublishPass(renderGraph, result);
            AddHistoryCopyPass(renderGraph, depth, normals, historyDepth, historyNormals, constants);

            history.PreviousViewProjection = viewProjection;
            history.HistoryValid = true;

            var giFrameData = frameData.Create<ScreenSpaceGIFrameData>();
            giFrameData.Irradiance = result;
            giFrameData.Raw = raw;
        }

        class DepthPyramidPassData
        {
            public ComputeShader shader;
            public int copyKernel;
            public int downsampleKernel;
            public TextureHandle depth;
            public TextureHandle pyramid;
            public Vector2Int[] sizes;
            public Vector2Int[] offsets;
            public int[] sourceOffsetAndLimit = new int[4];
            public int[] destinationOffsetAndSize = new int[4];
        }

        TextureHandle AddDepthPyramidPass(RenderGraph renderGraph, TextureHandle depth, ScreenSpaceGIConstants constants)
        {
            Vector2Int atlasSize = LayoutDepthPyramid(constants.Width, constants.Height);
            TextureHandle pyramid = renderGraph.CreateTexture(StorageDesc(atlasSize.x, atlasSize.y, GraphicsFormat.R32_SFloat, "_SagaDepthPyramid"));

            using (var builder = renderGraph.AddUnsafePass<DepthPyramidPassData>("Saga SSGI Depth Pyramid", out var passData))
            {
                passData.shader = resources.DepthPyramid;
                passData.copyKernel = copyDepthKernel;
                passData.downsampleKernel = downsampleDepthKernel;
                passData.depth = depth;
                passData.pyramid = pyramid;
                passData.sizes = mipSizes;
                passData.offsets = mipOffsets;
                builder.UseTexture(depth);
                builder.UseTexture(pyramid, AccessFlags.ReadWrite);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (DepthPyramidPassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    Vector2Int fullSize = data.sizes[0];

                    data.destinationOffsetAndSize[0] = 0;
                    data.destinationOffsetAndSize[1] = 0;
                    data.destinationOffsetAndSize[2] = fullSize.x;
                    data.destinationOffsetAndSize[3] = fullSize.y;
                    cmd.SetComputeIntParams(data.shader, DestinationOffsetAndSizeId, data.destinationOffsetAndSize);
                    cmd.SetComputeTextureParam(data.shader, data.copyKernel, SourceDepthId, data.depth);
                    cmd.SetComputeTextureParam(data.shader, data.copyKernel, DepthPyramidRWId, data.pyramid);
                    cmd.DispatchCompute(data.shader, data.copyKernel, (fullSize.x + 7) / 8, (fullSize.y + 7) / 8, 1);

                    cmd.SetComputeTextureParam(data.shader, data.downsampleKernel, DepthPyramidRWId, data.pyramid);
                    for (int mip = 1; mip < data.sizes.Length; mip++)
                    {
                        Vector2Int source = data.sizes[mip - 1];
                        Vector2Int destination = data.sizes[mip];
                        data.sourceOffsetAndLimit[0] = data.offsets[mip - 1].x;
                        data.sourceOffsetAndLimit[1] = data.offsets[mip - 1].y;
                        data.sourceOffsetAndLimit[2] = source.x - 1;
                        data.sourceOffsetAndLimit[3] = source.y - 1;
                        data.destinationOffsetAndSize[0] = data.offsets[mip].x;
                        data.destinationOffsetAndSize[1] = data.offsets[mip].y;
                        data.destinationOffsetAndSize[2] = destination.x;
                        data.destinationOffsetAndSize[3] = destination.y;
                        cmd.SetComputeIntParams(data.shader, SourceOffsetAndLimitId, data.sourceOffsetAndLimit);
                        cmd.SetComputeIntParams(data.shader, DestinationOffsetAndSizeId, data.destinationOffsetAndSize);
                        cmd.DispatchCompute(data.shader, data.downsampleKernel, (destination.x + 7) / 8, (destination.y + 7) / 8, 1);
                    }
                });
            }
            return pyramid;
        }

        class TracePassData
        {
            public ComputeShader shader;
            public int traceKernel;
            public int reprojectKernel;
            public ScreenSpaceGIConstants constants;
            public TextureHandle depthPyramid;
            public TextureHandle normals;
            public TextureHandle motionVectors;
            public TextureHandle historyDepth;
            public TextureHandle colorPyramid;
            public TextureHandle hitPoints;
            public TextureHandle output;
            public Texture owenScrambled;
            public Texture scramblingTile;
            public Texture rankingTile;
            public Vector4[] mipOffsets;
            public int raySteps;
            public float thicknessScale;
            public float thicknessBias;
            public int frameIndex;
            public int colorPyramidValid;
        }

        TextureHandle AddTracePass(RenderGraph renderGraph, UniversalCameraData cameraData, TextureHandle depthPyramid, TextureHandle normals, TextureHandle motionVectors, TextureHandle historyDepth, TextureHandle colorPyramid, ScreenSpaceGIConstants constants)
        {
            TextureHandle output = renderGraph.CreateTexture(StorageDesc(constants.Width, constants.Height, GraphicsFormat.R16G16B16A16_SFloat, "_SagaSSGIRaw"));

            using (var builder = renderGraph.AddUnsafePass<TracePassData>("Saga SSGI Trace", out var passData))
            {
                Camera camera = cameraData.camera;
                float near = camera.nearClipPlane;
                float far = camera.farClipPlane;
                float thickness = settings.DepthBufferThickness;

                passData.shader = resources.ScreenSpaceGI;
                passData.traceKernel = traceKernel;
                passData.reprojectKernel = reprojectKernel;
                passData.constants = constants;
                passData.depthPyramid = depthPyramid;
                passData.normals = normals;
                passData.motionVectors = motionVectors;
                passData.historyDepth = historyDepth;
                passData.colorPyramid = colorPyramid;
                // pixel coordinates of each ray's hit; only lives inside this pass
                passData.hitPoints = builder.CreateTransientTexture(StorageDesc(constants.Width, constants.Height, GraphicsFormat.R16G16_UInt, "_SagaSSGIHitPoints"));
                passData.output = output;
                passData.owenScrambled = resources.OwenScrambledNoise;
                passData.scramblingTile = resources.ScramblingTile;
                passData.rankingTile = resources.RankingTile;
                passData.mipOffsets = mipOffsetVectors;
                passData.raySteps = settings.MaxRaySteps;
                // the back of a surface at (1 + thickness) times its linear depth, rewritten as scale and bias on reversed device depth
                passData.thicknessScale = 1f / (1f + thickness);
                passData.thicknessBias = -near / (far - near) * (thickness * passData.thicknessScale);
                // 16 frames through the blue-noise sequence before it repeats
                passData.frameIndex = Time.frameCount % 16;
                passData.colorPyramidValid = history.ColorPyramidValid ? 1 : 0;

                builder.UseTexture(depthPyramid);
                builder.UseTexture(normals);
                builder.UseTexture(motionVectors);
                builder.UseTexture(historyDepth);
                builder.UseTexture(colorPyramid);
                builder.UseTexture(output, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (TracePassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    ComputeShader shader = data.shader;
                    data.constants.Push(cmd, shader);
                    cmd.SetComputeVectorArrayParam(shader, DepthPyramidMipOffsetsId, data.mipOffsets);
                    cmd.SetComputeIntParam(shader, RayStepsId, data.raySteps);
                    cmd.SetComputeFloatParam(shader, ThicknessScaleId, data.thicknessScale);
                    cmd.SetComputeFloatParam(shader, ThicknessBiasId, data.thicknessBias);
                    cmd.SetComputeIntParam(shader, FrameIndexId, data.frameIndex);
                    cmd.SetComputeIntParam(shader, ColorPyramidValidId, data.colorPyramidValid);

                    cmd.SetComputeTextureParam(shader, data.traceKernel, DepthPyramidId, data.depthPyramid);
                    cmd.SetComputeTextureParam(shader, data.traceKernel, NormalsId, data.normals);
                    cmd.SetComputeTextureParam(shader, data.traceKernel, OwenScrambledId, data.owenScrambled);
                    cmd.SetComputeTextureParam(shader, data.traceKernel, ScramblingTileId, data.scramblingTile);
                    cmd.SetComputeTextureParam(shader, data.traceKernel, RankingTileId, data.rankingTile);
                    cmd.SetComputeTextureParam(shader, data.traceKernel, HitPointsRWId, data.hitPoints);
                    cmd.DispatchCompute(shader, data.traceKernel, data.constants.GroupsX, data.constants.GroupsY, 1);

                    cmd.SetComputeTextureParam(shader, data.reprojectKernel, DepthPyramidId, data.depthPyramid);
                    cmd.SetComputeTextureParam(shader, data.reprojectKernel, HitPointsId, data.hitPoints);
                    cmd.SetComputeTextureParam(shader, data.reprojectKernel, MotionVectorsId, data.motionVectors);
                    cmd.SetComputeTextureParam(shader, data.reprojectKernel, HistoryDepthId, data.historyDepth);
                    cmd.SetComputeTextureParam(shader, data.reprojectKernel, ColorPyramidId, data.colorPyramid);
                    cmd.SetComputeTextureParam(shader, data.reprojectKernel, IndirectDiffuseRWId, data.output);
                    cmd.DispatchCompute(shader, data.reprojectKernel, data.constants.GroupsX, data.constants.GroupsY, 1);
                });
            }
            return output;
        }

        class ValidationPassData
        {
            public ComputeShader shader;
            public int kernel;
            public ScreenSpaceGIConstants constants;
            public TextureHandle depth;
            public TextureHandle normals;
            public TextureHandle motionVectors;
            public TextureHandle historyDepth;
            public TextureHandle historyNormals;
            public TextureHandle output;
            public float pixelSpreadAngleTangent;
            public float historyValidity;
        }

        TextureHandle AddValidationPass(RenderGraph renderGraph, TextureHandle depth, TextureHandle normals, TextureHandle motionVectors, TextureHandle historyDepth, TextureHandle historyNormals, ScreenSpaceGIConstants constants, float pixelSpreadAngleTangent, float historyValidity)
        {
            TextureHandle output = renderGraph.CreateTexture(StorageDesc(constants.Width, constants.Height, GraphicsFormat.R8_UInt, "_SagaSSGIValidation"));

            using (var builder = renderGraph.AddUnsafePass<ValidationPassData>("Saga SSGI Validate History", out var passData))
            {
                passData.shader = resources.TemporalFilter;
                passData.kernel = validateHistoryKernel;
                passData.constants = constants;
                passData.depth = depth;
                passData.normals = normals;
                passData.motionVectors = motionVectors;
                passData.historyDepth = historyDepth;
                passData.historyNormals = historyNormals;
                passData.output = output;
                passData.pixelSpreadAngleTangent = pixelSpreadAngleTangent;
                passData.historyValidity = historyValidity;

                builder.UseTexture(depth);
                builder.UseTexture(normals);
                builder.UseTexture(motionVectors);
                builder.UseTexture(historyDepth);
                builder.UseTexture(historyNormals);
                builder.UseTexture(output, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (ValidationPassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    data.constants.Push(cmd, data.shader);
                    cmd.SetComputeFloatParam(data.shader, PixelSpreadAngleTangentId, data.pixelSpreadAngleTangent);
                    cmd.SetComputeFloatParam(data.shader, HistoryValidityId, data.historyValidity);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, DepthId, data.depth);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, NormalsId, data.normals);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, MotionVectorsId, data.motionVectors);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, HistoryDepthId, data.historyDepth);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, HistoryNormalsId, data.historyNormals);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, ValidationRWId, data.output);
                    cmd.DispatchCompute(data.shader, data.kernel, data.constants.GroupsX, data.constants.GroupsY, 1);
                });
            }
            return output;
        }

        class TemporalPassData
        {
            public ComputeShader shader;
            public int accumulateKernel;
            public int copyKernel;
            public ScreenSpaceGIConstants constants;
            public TextureHandle input;
            public TextureHandle depth;
            public TextureHandle motionVectors;
            public TextureHandle validation;
            public TextureHandle historySignal;
            public TextureHandle historySampleCount;
            public TextureHandle output;
            public TextureHandle outputSampleCount;
            public float historyValidity;
        }

        TextureHandle AddTemporalPass(RenderGraph renderGraph, string passName, TextureHandle input, TextureHandle historySignal, TextureHandle historySampleCount, TextureHandle depth, TextureHandle motionVectors, TextureHandle validation, ScreenSpaceGIConstants constants, float historyValidity)
        {
            TextureHandle output = renderGraph.CreateTexture(StorageDesc(constants.Width, constants.Height, GraphicsFormat.R16G16B16A16_SFloat, "_SagaSSGITemporal"));

            using (var builder = renderGraph.AddUnsafePass<TemporalPassData>(passName, out var passData))
            {
                passData.shader = resources.TemporalFilter;
                passData.accumulateKernel = temporalAccumulationKernel;
                passData.copyKernel = copyHistoryKernel;
                passData.constants = constants;
                passData.input = input;
                passData.depth = depth;
                passData.motionVectors = motionVectors;
                passData.validation = validation;
                passData.historySignal = historySignal;
                passData.historySampleCount = historySampleCount;
                passData.output = output;
                passData.outputSampleCount = builder.CreateTransientTexture(StorageDesc(constants.Width, constants.Height, GraphicsFormat.R16_SFloat, "_SagaSSGITemporalSampleCount"));
                passData.historyValidity = historyValidity;

                builder.UseTexture(input);
                builder.UseTexture(depth);
                builder.UseTexture(motionVectors);
                builder.UseTexture(validation);
                builder.UseTexture(historySignal, AccessFlags.ReadWrite);
                builder.UseTexture(historySampleCount, AccessFlags.ReadWrite);
                builder.UseTexture(output, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (TemporalPassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    ComputeShader shader = data.shader;
                    data.constants.Push(cmd, shader);
                    cmd.SetComputeFloatParam(shader, HistoryValidityId, data.historyValidity);

                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, DepthId, data.depth);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, MotionVectorsId, data.motionVectors);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, ValidationId, data.validation);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, DenoiseInputId, data.input);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, HistorySignalId, data.historySignal);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, HistorySampleCountId, data.historySampleCount);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, AccumulationRWId, data.output);
                    cmd.SetComputeTextureParam(shader, data.accumulateKernel, AccumulationSampleCountRWId, data.outputSampleCount);
                    cmd.DispatchCompute(shader, data.accumulateKernel, data.constants.GroupsX, data.constants.GroupsY, 1);

                    // history keeps the temporal result before the spatial filter, as HDRP does
                    cmd.SetComputeTextureParam(shader, data.copyKernel, CopySignalId, data.output);
                    cmd.SetComputeTextureParam(shader, data.copyKernel, CopySampleCountId, data.outputSampleCount);
                    cmd.SetComputeTextureParam(shader, data.copyKernel, HistorySignalRWId, data.historySignal);
                    cmd.SetComputeTextureParam(shader, data.copyKernel, HistorySampleCountRWId, data.historySampleCount);
                    cmd.DispatchCompute(shader, data.copyKernel, data.constants.GroupsX, data.constants.GroupsY, 1);
                });
            }
            return output;
        }

        class BilateralPassData
        {
            public ComputeShader shader;
            public int pointKernel;
            public int filterKernel;
            public ScreenSpaceGIConstants constants;
            public TextureHandle input;
            public TextureHandle depth;
            public TextureHandle normals;
            public TextureHandle output;
            public GraphicsBuffer pointDistribution;
            public Texture owenScrambled;
            public float radius;
            public float pixelSpreadAngleTangent;
            public int jitterPeriod;
        }

        TextureHandle AddBilateralPass(RenderGraph renderGraph, string passName, TextureHandle input, TextureHandle depth, TextureHandle normals, ScreenSpaceGIConstants constants, float pixelSpreadAngleTangent, float radius, int jitterPeriod)
        {
            TextureHandle output = renderGraph.CreateTexture(StorageDesc(constants.Width, constants.Height, GraphicsFormat.R16G16B16A16_SFloat, "_SagaSSGIDenoised"));

            using (var builder = renderGraph.AddUnsafePass<BilateralPassData>(passName, out var passData))
            {
                passData.shader = resources.DiffuseDenoiser;
                passData.pointKernel = pointDistributionKernel;
                passData.filterKernel = bilateralFilterKernel;
                passData.constants = constants;
                passData.input = input;
                passData.depth = depth;
                passData.normals = normals;
                passData.output = output;
                passData.pointDistribution = history.PointDistribution;
                passData.owenScrambled = resources.OwenScrambledNoise;
                passData.radius = radius;
                passData.pixelSpreadAngleTangent = pixelSpreadAngleTangent;
                passData.jitterPeriod = jitterPeriod;

                builder.UseTexture(input);
                builder.UseTexture(depth);
                builder.UseTexture(normals);
                builder.UseTexture(output, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (BilateralPassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    ComputeShader shader = data.shader;
                    data.constants.Push(cmd, shader);

                    // HDRP builds these 64 points once; 64 threads is cheap enough to redo per pass and skip the bookkeeping
                    cmd.SetComputeTextureParam(shader, data.pointKernel, OwenScrambledId, data.owenScrambled);
                    cmd.SetComputeBufferParam(shader, data.pointKernel, PointDistributionRWId, data.pointDistribution);
                    cmd.DispatchCompute(shader, data.pointKernel, 1, 1, 1);

                    cmd.SetComputeFloatParam(shader, DenoiserFilterRadiusId, data.radius);
                    cmd.SetComputeFloatParam(shader, PixelSpreadAngleTangentId, data.pixelSpreadAngleTangent);
                    cmd.SetComputeIntParam(shader, JitterFramePeriodId, data.jitterPeriod);
                    cmd.SetComputeBufferParam(shader, data.filterKernel, PointDistributionId, data.pointDistribution);
                    cmd.SetComputeTextureParam(shader, data.filterKernel, DepthId, data.depth);
                    cmd.SetComputeTextureParam(shader, data.filterKernel, NormalsId, data.normals);
                    cmd.SetComputeTextureParam(shader, data.filterKernel, DenoiseInputId, data.input);
                    cmd.SetComputeTextureParam(shader, data.filterKernel, DenoiseOutputRWId, data.output);
                    cmd.DispatchCompute(shader, data.filterKernel, data.constants.GroupsX, data.constants.GroupsY, 1);
                });
            }
            return output;
        }

        class PublishPassData
        {
            public TextureHandle result;
        }

        void AddPublishPass(RenderGraph renderGraph, TextureHandle result)
        {
            using (var builder = renderGraph.AddUnsafePass<PublishPassData>("Saga SSGI Publish", out var passData))
            {
                passData.result = result;
                builder.UseTexture(result);
                // registering the global keeps the texture alive until Saga/Standard's forward pass samples it by name
                builder.SetGlobalTextureAfterPass(result, GITextureId);
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PublishPassData data, UnsafeGraphContext context) =>
                {
                    // scoped to this camera's opaques; the colour pyramid pass turns it off again before transparents
                    CommandBufferHelpers.GetNativeCommandBuffer(context.cmd).SetKeyword(ScreenSpaceGIKeyword, true);
                });
            }
        }

        class HistoryCopyPassData
        {
            public ComputeShader shader;
            public int kernel;
            public ScreenSpaceGIConstants constants;
            public TextureHandle depth;
            public TextureHandle normals;
            public TextureHandle historyDepth;
            public TextureHandle historyNormals;
        }

        void AddHistoryCopyPass(RenderGraph renderGraph, TextureHandle depth, TextureHandle normals, TextureHandle historyDepth, TextureHandle historyNormals, ScreenSpaceGIConstants constants)
        {
            using (var builder = renderGraph.AddUnsafePass<HistoryCopyPassData>("Saga SSGI Store Depth Normals", out var passData))
            {
                passData.shader = resources.TemporalFilter;
                passData.kernel = copyDepthNormalsKernel;
                passData.constants = constants;
                passData.depth = depth;
                passData.normals = normals;
                passData.historyDepth = historyDepth;
                passData.historyNormals = historyNormals;
                builder.UseTexture(depth);
                builder.UseTexture(normals);
                builder.UseTexture(historyDepth, AccessFlags.Write);
                builder.UseTexture(historyNormals, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (HistoryCopyPassData data, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    data.constants.Push(cmd, data.shader);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, DepthId, data.depth);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, NormalsId, data.normals);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, HistoryDepthRWId, data.historyDepth);
                    cmd.SetComputeTextureParam(data.shader, data.kernel, HistoryNormalsRWId, data.historyNormals);
                    cmd.DispatchCompute(data.shader, data.kernel, data.constants.GroupsX, data.constants.GroupsY, 1);
                });
            }
        }
    }
}
