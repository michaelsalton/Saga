using Saga.UI;
using Saga.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.DevTools
{
    // a panel of its own above the loading cover: load and first-draw hitches happen under the cover, and they're what this is for
    [DisallowMultipleComponent]
    public class FrameTimeOverlay : MonoBehaviour
    {
        // seconds between label refreshes; a number rewritten every frame is a blur
        const float LabelInterval = 0.25f;

        static FrameTimeOverlay instance;

        readonly FrameTiming[] latestTiming = new FrameTiming[1];
        UIDocument document;
        PanelSettings panelSettings;
        VisualElement box;
        FrameGraph graph;
        Label readout;
        float labelTimer;
        float worstSinceLabel;
        int framesSinceLabel;
        float secondsSinceLabel;

        bool shown;

        // spawned on first show, so a session that never asks for the graph pays nothing for it
        public static bool Visible
        {
            get => instance != null && instance.shown;
            set
            {
                if (instance == null && !value) return;
                if (instance == null) Spawn();
                if (instance == null) return;
                instance.shown = value;
                instance.box.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                // no Update while hidden; the graph resumes from the history it had when it was turned off
                instance.enabled = value;
                SagaGrass.ReadBackCounts = value;
            }
        }

        static void Spawn()
        {
            // the loading screen's settings, project override or package default; copied for its theme, so the label has a font without this assembly shipping an asset of its own
            var loaded = LoadingScreen.LoadSettings();
            if (loaded == null || loaded.panelSettings == null)
            {
                Debug.LogWarning("[FrameTimeOverlay] No loading screen panel settings to copy; the frame graph has no panel to draw on.");
                return;
            }

            var host = new GameObject("FrameTimeOverlay");
            // inactive while components go on, so the document's first enable already has its panel settings
            host.SetActive(false);
            var overlay = host.AddComponent<FrameTimeOverlay>();
            overlay.panelSettings = Instantiate(loaded.panelSettings);
            // one above the cover; equal sort orders draw in no fixed order
            overlay.panelSettings.sortingOrder = loaded.panelSettings.sortingOrder + 1;
            overlay.document = host.AddComponent<UIDocument>();
            overlay.document.panelSettings = overlay.panelSettings;
            DontDestroyOnLoad(host);
            host.SetActive(true);
            instance = overlay;
            overlay.Build();
        }

        void OnDestroy()
        {
            if (panelSettings != null) Destroy(panelSettings);
            if (instance == this) instance = null;
        }

        void Build()
        {
            VisualElement root = document.rootVisualElement;
            // the panel sits above the game's; anything pickable here would swallow clicks meant for the menus
            root.pickingMode = PickingMode.Ignore;

            box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.position = Position.Absolute;
            box.style.right = 12;
            box.style.bottom = 12;
            box.style.width = 320;
            box.style.backgroundColor = new Color(0f, 0f, 0f, 0.6f);
            box.style.paddingLeft = 6;
            box.style.paddingRight = 6;
            box.style.paddingTop = 4;
            box.style.paddingBottom = 6;

            readout = new Label { pickingMode = PickingMode.Ignore };
            readout.style.color = Color.white;
            readout.style.fontSize = 12;
            box.Add(readout);

            graph = new FrameGraph();
            graph.style.height = 80;
            box.Add(graph);

            root.Add(box);
        }

        void Update()
        {
            if (graph == null) return;
            // unscaled: deltaTime reads 0 while paused, and the menus' frame cost still counts
            float frameMilliseconds = Time.unscaledDeltaTime * 1000f;
            graph.Push(frameMilliseconds);
            worstSinceLabel = Mathf.Max(worstSinceLabel, frameMilliseconds);
            framesSinceLabel++;
            secondsSinceLabel += Time.unscaledDeltaTime;

            // asks the engine to record this frame; the numbers that come back are a few frames old, from when the GPU actually finished
            FrameTimingManager.CaptureFrameTimings();

            labelTimer -= Time.unscaledDeltaTime;
            if (labelTimer > 0f) return;
            labelTimer = LabelInterval;
            // frames counted over the interval, not 1000 / this frame's ms: one frame's inverse jumps by hundreds at high fps
            float framesPerSecond = secondsSinceLabel > 0f ? framesSinceLabel / secondsSinceLabel : 0f;
            readout.text = Readout(frameMilliseconds, framesPerSecond) + GrassReadout();
            worstSinceLabel = 0f;
            framesSinceLabel = 0;
            secondsSinceLabel = 0f;
        }

        string Readout(float frameMilliseconds, float framesPerSecond)
        {
            string text = $"{framesPerSecond:0} fps   frame {frameMilliseconds:0.0} ms   worst {worstSinceLabel:0.0}";
            // needs Frame Timing Stats in Player Settings; without it, or on a graphics API that can't time the GPU, the split is unavailable
            if (!FrameTimingManager.IsFeatureEnabled() || FrameTimingManager.GetLatestTimings(1, latestTiming) == 0) return text + "\ncpu/gpu split off (Player Settings > Frame Timing Stats)";
            FrameTiming timing = latestTiming[0];
            // wait is the main thread blocked on the GPU, which cpuFrameTime would count as CPU time; a large wait means the GPU is the bottleneck
            return text + $"\nmain {timing.cpuMainThreadFrameTime:0.0}   render {timing.cpuRenderThreadFrameTime:0.0}   wait {timing.cpuMainThreadPresentWaitTime:0.0}   gpu {timing.gpuFrameTime:0.0} ms";
        }

        string GrassReadout()
        {
            uint clumps = 0, shadowClumps = 0, triangles = 0;
            // every 0.25 s with the label, so the scene search costs nothing that shows
            foreach (SagaGrass grass in FindObjectsByType<SagaGrass>(FindObjectsSortMode.None))
            {
                // a disabled component stops reading back, so its last count would otherwise stay on screen
                if (!grass.isActiveAndEnabled) continue;
                clumps += grass.VisibleInstanceCount;
                shadowClumps += grass.ShadowInstanceCount;
                triangles += grass.VisibleInstanceCount * grass.TrianglesPerClump;
            }
            return $"\ngrass {clumps:N0} clumps   {triangles:N0} tris   shadow {shadowClumps:N0} clumps";
        }
    }
}
