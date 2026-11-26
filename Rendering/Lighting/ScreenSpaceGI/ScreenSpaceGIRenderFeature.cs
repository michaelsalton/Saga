using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // the compute shaders and HDRP's blue-noise tables the SSGI chain runs on; filled in automatically in the editor
    [Serializable]
    public class ScreenSpaceGIResources
    {
        public const string Folder = "Packages/com.saltbox.saga/Rendering/Lighting/ScreenSpaceGI/";

        public ComputeShader DepthPyramid;
        public ComputeShader ScreenSpaceGI;
        public ComputeShader TemporalFilter;
        public ComputeShader DiffuseDenoiser;
        public ComputeShader ColorPyramid;
        // a 256-entry, 256-dimension Owen-scrambled Sobol sequence
        public Texture2D OwenScrambledNoise;
        // Heitz et al.'s per-pixel tiles that turn that sequence's error into blue noise at 8 samples per pixel
        public Texture2D ScramblingTile;
        public Texture2D RankingTile;

        public bool IsComplete =>
            DepthPyramid != null && ScreenSpaceGI != null && TemporalFilter != null && DiffuseDenoiser != null && ColorPyramid != null &&
            OwenScrambledNoise != null && ScramblingTile != null && RankingTile != null;

#if UNITY_EDITOR
        // true if anything was assigned, so the caller can mark the asset dirty
        public bool AssignMissing()
        {
            bool changed = false;
            changed |= Load(ref DepthPyramid, "SagaDepthPyramid.compute");
            changed |= Load(ref ScreenSpaceGI, "SagaScreenSpaceGI.compute");
            changed |= Load(ref TemporalFilter, "SagaTemporalFilter.compute");
            changed |= Load(ref DiffuseDenoiser, "SagaDiffuseDenoiser.compute");
            changed |= Load(ref ColorPyramid, "SagaColorPyramid.compute");
            changed |= Load(ref OwenScrambledNoise, "Noise/OwenScrambledNoise256.png");
            changed |= Load(ref ScramblingTile, "Noise/ScramblingTile8SPP.png");
            changed |= Load(ref RankingTile, "Noise/RankingTile8SPP.png");
            return changed;
        }

        static bool Load<T>(ref T field, string fileName) where T : UnityEngine.Object
        {
            if (field != null) return false;
            field = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(Folder + fileName);
            return field != null;
        }
#endif
    }

    public class ScreenSpaceGIRenderFeature : ScriptableRendererFeature
    {
        [Tooltip("Assign the Saga/ScreenSpaceGI shader (debug views only). The material is created and owned by the feature.")]
        [SerializeField] Shader screenSpaceGIShader;
        [SerializeField] ScreenSpaceGIResources resources = new ScreenSpaceGIResources();
        [SerializeField] ScreenSpaceGISettings settings = new ScreenSpaceGISettings();

        Material material;
        ScreenSpaceGIHistory history;
        ScreenSpaceGITracePass tracePass;
        ScreenSpaceGIHistoryPass historyPass;
        ScreenSpaceGIDebugPass debugPass;

        public override void Create()
        {
#if UNITY_EDITOR
            bool changed = resources.AssignMissing();
            if (screenSpaceGIShader == null)
            {
                screenSpaceGIShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(ScreenSpaceGIResources.Folder + "ScreenSpaceGI.shader");
                changed |= screenSpaceGIShader != null;
            }
            if (changed)
                UnityEditor.EditorUtility.SetDirty(this);
#endif
            history?.Release();
            history = new ScreenSpaceGIHistory();
            // after the depth-normals prepass and motion vectors, before opaques shade and read the result
            tracePass = new ScreenSpaceGITracePass { renderPassEvent = RenderPassEvent.AfterRenderingPrePasses };
            // after URP's opaque-texture copy at AfterRenderingSkybox, so the resolved lit image exists
            historyPass = new ScreenSpaceGIHistoryPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            debugPass = new ScreenSpaceGIDebugPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
            CoreUtils.Destroy(material);
            material = screenSpaceGIShader != null ? CoreUtils.CreateEngineMaterial(screenSpaceGIShader) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!resources.IsComplete || !SystemInfo.supportsComputeShaders) return;

            tracePass.Setup(resources, history, settings);
            historyPass.Setup(resources, history);
            renderer.EnqueuePass(tracePass);
            renderer.EnqueuePass(historyPass);

            if (settings.DebugView == ScreenSpaceGIDebugView.Off || material == null) return;
            debugPass.Setup(material, history, settings);
            renderer.EnqueuePass(debugPass);
        }

        protected override void Dispose(bool disposing)
        {
            // otherwise a removed feature would leave every Saga material sampling a stale texture
            Shader.SetKeyword(ScreenSpaceGITracePass.ScreenSpaceGIKeyword, false);
            history?.Release();
            history = null;
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
