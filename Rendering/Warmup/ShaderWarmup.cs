using System.IO;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Rendering
{
    // compiles recorded pipeline states ahead of their first draw, so the first look at water costs nothing instead of a driver compile mid-frame
    public static class ShaderWarmup
    {
        // the project's own settings (its traces) under any Resources/Saga folder; the package's empty default otherwise
        const string SettingsResourcePath = "Saga/ShaderWarmupSettings";
        const string DefaultSettingsResourcePath = "SagaDefaults/ShaderWarmupSettings";
        const string TraceExtension = ".graphicsstate";

        static GraphicsStateCollection active;
        static GraphicsStateCollection trace;
        static JobHandle batch;
        static int statesPerFrame;
        static bool traceCacheMisses;

        // true with nothing to warm, so a project without a collection never waits on one
        public static bool IsComplete => active == null || active.isWarmedUp;

        public static float Progress => active == null || active.totalGraphicsStateCount == 0 ? 1f : (float)active.completedWarmupCount / active.totalGraphicsStateCount;

        public static string ActiveName => active != null ? active.name : null;

        public static bool IsTracing => trace != null && trace.isTracing;

        // states drawn this session that the collection didn't contain; null unless cache-miss tracing is on
        public static GraphicsStateCollection CacheMisses => active != null ? active.cacheMissCollection : null;

        // with domain reload off, last session's collection and job handle would carry over
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active = null;
            trace = null;
            batch = default;
        }

        // before the first scene, so the warmup runs under the main menu instead of after it
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            var settings = Resources.Load<ShaderWarmupSettings>(SettingsResourcePath) ?? Resources.Load<ShaderWarmupSettings>(DefaultSettingsResourcePath);
            if (settings == null) return;
            active = Match(settings);
            if (active == null)
            {
                Debug.Log($"[ShaderWarmup] No collection for {SystemInfo.graphicsDeviceType} on {Application.platform}; first draws will compile their pipeline states live.");
                return;
            }
            statesPerFrame = settings.statesPerFrame;
            traceCacheMisses = settings.traceCacheMisses && Debug.isDebugBuild;

            var host = new GameObject("ShaderWarmup");
            host.AddComponent<ShaderWarmupHost>();
            Object.DontDestroyOnLoad(host);
        }

        // the same API and platform is required; the same quality level is preferred, since shadow and AO settings change which variants draw
        static GraphicsStateCollection Match(ShaderWarmupSettings settings)
        {
            string quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            GraphicsStateCollection sameApi = null;
            foreach (var collection in settings.collections)
            {
                if (collection == null) continue;
                if (collection.graphicsDeviceType != SystemInfo.graphicsDeviceType || collection.runtimePlatform != Application.platform) continue;
                if (collection.qualityLevelName == quality) return collection;
                sameApi ??= collection;
            }
            return sameApi;
        }

        // one batch per frame, started only once the last one finished, so a slow driver never makes the main thread wait
        internal static void Step()
        {
            if (active == null || active.isWarmedUp || !batch.IsCompleted) return;
            batch.Complete();
            batch = active.WarmUpProgressively(statesPerFrame, default, traceCacheMisses);
        }

        // a job still compiling when Play ends would outlive the session
        internal static void Shutdown()
        {
            batch.Complete();
            if (IsTracing) trace.EndTrace();
        }

        // records every shader variant and pipeline state drawn from now on; play through the game, then EndTrace
        public static bool BeginTrace()
        {
            trace = new GraphicsStateCollection();
            return trace.BeginTrace();
        }

        // returns where the trace went
        public static string EndTrace()
        {
            if (!IsTracing) return null;
            trace.EndTrace();
            return Save(trace, TraceName());
        }

        // the gaps this session found in the active collection, saved the same way as a trace so the two can be merged
        public static string SaveCacheMisses()
        {
            var misses = CacheMisses;
            if (misses == null || misses.variantCount == 0) return null;
            return Save(misses, TraceName() + "_Misses");
        }

        static string Save(GraphicsStateCollection collection, string name)
        {
#if UNITY_EDITOR
            // straight into the project; traced with the Editor's device and Game view targets, so only good for checking the pipeline works
            string path = $"Assets/{name}{TraceExtension}";
            collection.SaveToFile(path);
            UnityEditor.AssetDatabase.ImportAsset(path);
            return path;
#else
            // to the Editor if one is attached (Development Build with Autoconnect Profiler), and to disk either way so it can be copied off the machine
            collection.SendToEditor(name);
            string path = Path.Combine(Application.persistentDataPath, name + TraceExtension);
            collection.SaveToFile(path);
            return path;
#endif
        }

        // everything the warmup matches on, so a folder of traces says what each one is for
        static string TraceName()
        {
            string quality = QualitySettings.names[QualitySettings.GetQualityLevel()].Replace(' ', '_');
            return $"PSO_{Application.platform}_{SystemInfo.graphicsDeviceType}_{quality}";
        }
    }
}
