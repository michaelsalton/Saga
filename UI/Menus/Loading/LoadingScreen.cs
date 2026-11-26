using System;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UIElements;
using Random = UnityEngine.Random;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class LoadingScreen : SceneCover
    {
        // Resources path; the game supplies this asset, so Saga only knows its name
        // the game's own settings under any Resources/Saga folder win; the package's default otherwise, under a separate path so the two never collide
        public const string SettingsResourcePath = "Saga/LoadingScreenSettings";
        public const string DefaultSettingsResourcePath = "SagaDefaults/LoadingScreenSettings";

        public static LoadingScreenSettings LoadSettings() =>
            Resources.Load<LoadingScreenSettings>(SettingsResourcePath) ?? Resources.Load<LoadingScreenSettings>(DefaultSettingsResourcePath);

        LoadingScreenSettings settings;
        PanelRenderer panelRenderer;
        VisualElement screen;
        VisualElement spinner;
        Label tipLabel;
        Label prompt;
        IDisposable pressSubscription;
        bool visible;
        bool prompting;
        int lastTipIndex = -1;

        // before the first scene, so the cover exists whichever scene Play was pressed in
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Spawn()
        {
            var loaded = LoadSettings();
            if (loaded == null)
            {
                Debug.LogWarning($"No Resources/{SettingsResourcePath} or Resources/{DefaultSettingsResourcePath} asset; scene loads will cut instead of covering.");
                return;
            }

            var host = new GameObject("SceneCover");
            // inactive while components go on, so the panel and Awake both see the settings instead of empty fields
            host.SetActive(false);
            var renderer = host.AddComponent<PanelRenderer>();
            renderer.panelSettings = loaded.panelSettings;
            renderer.visualTreeAsset = loaded.template;
            var cover = host.AddComponent<LoadingScreen>();
            cover.settings = loaded;
            // a Single load destroys everything in the open scenes; this moves the cover out of them
            DontDestroyOnLoad(host);
            host.SetActive(true);
            SceneLoader.SetCover(cover);
        }

        void Awake() => panelRenderer = GetComponent<PanelRenderer>();

        void OnEnable() => panelRenderer.RegisterUIReloadCallback(OnUIReload);

        void OnDisable() => panelRenderer.UnregisterUIReloadCallback(OnUIReload);

        // with domain reload off, a listener left from a prompt open at Play exit would fire into the next session
        void OnDestroy() => pressSubscription?.Dispose();

        void OnUIReload(PanelRenderer _, VisualElement root, int version)
        {
            screen = root.Q("loading-screen");
            spinner = root.Q("spinner");
            tipLabel = root.Q<Label>("tip");
            prompt = root.Q<Label>("prompt");
            // a live reload rebuilds the tree, so the new one has to match whatever state the cover is in
            screen.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            screen.style.opacity = visible ? 1f : 0f;
            spinner.style.display = prompting ? DisplayStyle.None : DisplayStyle.Flex;
            prompt.style.display = prompting ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Update()
        {
            if (!visible || spinner == null) return;
            // angle from total time, so after a hitch the spinner snaps to where it should be instead of lagging
            spinner.style.rotate = new Rotate(Angle.Degrees(Time.unscaledTime * settings.spinDegreesPerSecond % 360f));
            // sine remapped from -1..1 to the 0.4..1 band, so the prompt breathes without ever vanishing
            if (prompting) prompt.style.opacity = Mathf.Lerp(0.4f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * settings.promptPulseSpeed));
        }

        public override async Awaitable ShowAsync()
        {
            // the panel hasn't loaded yet; nothing to fade, so let the load go ahead uncovered
            if (screen == null) return;
            tipLabel.text = PickTip();
            visible = true;
            SetPrompting(false);
            screen.style.display = DisplayStyle.Flex;
            await FadeAsync(0f, 1f);
        }

        public override Awaitable WaitForContinueAsync()
        {
            var pressed = new AwaitableCompletionSource();
            // no panel means no prompt to read, and waiting on an invisible one would strand the player
            if (screen == null)
            {
                pressed.SetResult();
                return pressed.Awaitable;
            }
            SetPrompting(true);
            // fires when a button goes down, not while one is held, so a key still down from before can't skip the prompt
            pressSubscription = InputSystem.onAnyButtonPress.CallOnce(_ =>
            {
                pressSubscription = null;
                SetPrompting(false);
                pressed.SetResult();
            });
            return pressed.Awaitable;
        }

        void SetPrompting(bool show)
        {
            prompting = show;
            spinner.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            prompt.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public override async Awaitable HideAsync()
        {
            if (screen == null) return;
            await FadeAsync(1f, 0f);
            // display none takes it out of the panel entirely, so a hidden cover costs nothing and catches no clicks
            screen.style.display = DisplayStyle.None;
            visible = false;
        }

        async Awaitable FadeAsync(float from, float to)
        {
            // unscaled: the pause menu holds timeScale at 0 until the cover is opaque
            for (float elapsed = 0f; elapsed < settings.fadeDuration; elapsed += Time.unscaledDeltaTime)
            {
                screen.style.opacity = Mathf.SmoothStep(from, to, elapsed / settings.fadeDuration);
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
            screen.style.opacity = to;
        }

        string PickTip()
        {
            var tips = settings.tips;
            if (tips == null || tips.tips == null || tips.tips.Length == 0) return string.Empty;
            if (tips.tips.Length == 1) return tips.tips[0];
            // draw from the other n-1 and step over the last one, so a reroll never repeats it back to back
            int index = Random.Range(0, tips.tips.Length - 1);
            if (lastTipIndex >= 0 && index >= lastTipIndex) index++;
            lastTipIndex = index;
            return tips.tips[index];
        }
    }
}
