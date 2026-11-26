using Saga.UI;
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

            // asks the engine to record this frame; the numbers that come back are a few frames old, from when the GPU actually finished
            FrameTimingManager.CaptureFrameTimings();

            labelTimer -= Time.unscaledDeltaTime;
            if (labelTimer > 0f) return;
            labelTimer = LabelInterval;
            readout.text = Readout(frameMilliseconds);
            worstSinceLabel = 0f;
        }

        string Readout(float frameMilliseconds)
        {
            string text = $"frame {frameMilliseconds:0.0} ms   worst {worstSinceLabel:0.0}";
            // needs Frame Timing Stats in Player Settings; without it, or on a graphics API that can't time the GPU, the split is unavailable
            if (!FrameTimingManager.IsFeatureEnabled() || FrameTimingManager.GetLatestTimings(1, latestTiming) == 0) return text + "\ncpu/gpu split off (Player Settings > Frame Timing Stats)";
            // whichever side is larger is what the frame waits on; cutting the other one won't make it faster
            return text + $"\ncpu {latestTiming[0].cpuFrameTime:0.0} ms   gpu {latestTiming[0].gpuFrameTime:0.0} ms";
        }
    }
}
