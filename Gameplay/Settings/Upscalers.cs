using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Saga.Gameplay
{
    // the upscalers the Graphics page offers, by a stable id that settings.json stores; which ones a given machine can run is decided at runtime
    public static class Upscalers
    {
        // saved in settings files: never renumber, only append
        public const int Bilinear = 0;
        public const int Fsr1 = 1;
        public const int Stp = 2;
        public const int Fsr2 = 3;
        public const int Dlss = 4;
        public const int Count = 5;

        // the ids URP 17.7 registers each upscaler under, indexed by the constants above
        static readonly string[] PipelineIds = { "unity.bilinear", "amd.fsr1", "unity.stp", "amd.fsr2", "nvidia.dlss4" };

        // asked once per run: the DLSS check loads a native plugin and creates a device
        static readonly bool?[] available = new bool?[Count];
        static int selected = Bilinear;

        // with domain reload off, last session's answers and subscription would carry over
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            for (int i = 0; i < Count; i++) available[i] = null;
            selected = Bilinear;
            RenderPipelineManager.activeRenderPipelineCreated -= Reapply;
            RenderPipelineManager.activeRenderPipelineCreated += Reapply;
        }

        // temporal upscalers rebuild detail from jittered history, need motion vectors, and only run with MSAA off
        public static bool IsTemporal(int id) => id == Stp || id == Fsr2 || id == Dlss;

        public static bool IsAvailable(int id)
        {
            if (id < 0 || id >= Count) return false;
            available[id] ??= Check(id);
            return available[id].Value;
        }

        // a saved choice this machine can't run falls to STP, the one temporal upscaler that runs on any vendor
        public static int Resolve(int id)
        {
            if (IsAvailable(id)) return id;
            return IsAvailable(Stp) ? Stp : Bilinear;
        }

        // URP 17.7 picks its upscaler once, when the pipeline is created, and keeps it; SetUpscaler changes that pick until the next rebuild
        public static void Select(int id)
        {
            selected = id;
            Reapply();
        }

        // any change to the pipeline asset rebuilds the pipeline, which re-resolves from the asset's own priority list and forgets this choice
        static void Reapply()
        {
            if (RenderPipelineManager.currentPipeline is UniversalRenderPipeline pipeline) pipeline.SetUpscaler(PipelineIds[selected]);
        }

        static bool Check(int id)
        {
            switch (id)
            {
                case Bilinear: return true;
                // shader model 4.5
                case Fsr1: return FSRUtils.IsSupported();
                // compute shaders, and not GLES
                case Stp: return STP.IsSupported();
                case Fsr2: return CheckFsr2();
                case Dlss: return CheckDlss();
                default: return false;
            }
        }

        // URP knows whether each upscaler runs here (isSupportedOnDevice), but only behind an internal field, so the same checks are made here
        static bool CheckFsr2()
        {
#if ENABLE_AMD && ENABLE_AMD_MODULE
            // vendor-neutral: FSR 2 is compute shaders, so it runs on NVIDIA and Intel too; the plugin is what has to load
            if (!UnityEngine.AMD.AMDUnityPlugin.IsLoaded() && !UnityEngine.AMD.AMDUnityPlugin.Load()) return false;
            var device = UnityEngine.AMD.GraphicsDevice.device ?? UnityEngine.AMD.GraphicsDevice.CreateGraphicsDevice();
            return device != null;
#else
            return false;
#endif
        }

        static bool CheckDlss()
        {
#if ENABLE_NVIDIA && ENABLE_NVIDIA_MODULE
            // checked first, so an AMD or Intel machine never tries to load NVIDIA's plugin
            if (!SystemInfo.graphicsDeviceVendor.ToLowerInvariant().Contains("nvidia")) return false;
            if (!UnityEngine.NVIDIA.NVUnityPlugin.IsLoaded() && !UnityEngine.NVIDIA.NVUnityPlugin.Load()) return false;
            var device = UnityEngine.NVIDIA.GraphicsDevice.device ?? UnityEngine.NVIDIA.GraphicsDevice.CreateGraphicsDevice();
            // false on a GTX card: DLSS runs its network on the tensor cores only RTX cards have
            return device != null && device.IsFeatureAvailable(UnityEngine.NVIDIA.GraphicsDeviceFeature.DLSS);
#else
            return false;
#endif
        }
    }
}
