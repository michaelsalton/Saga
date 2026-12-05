using System;
using System.Linq;
using System.Threading;
using Saga.Audio;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Saga.UI
{
    // plays a StartupSequence card by card over an opaque background, then closes itself to uncover the screen under it, normally the main menu
    public class StartupScreen : UIScreen
    {
        public const string UssClassName = "startup";
        public const string CardUssClassName = UssClassName + "__card";
        public const string ImageUssClassName = UssClassName + "__image";
        public const string HeadingUssClassName = UssClassName + "__heading";
        public const string BodyUssClassName = UssClassName + "__body";
        public const string PromptUssClassName = UssClassName + "__prompt";
        public const string ControlsUssClassName = UssClassName + "__controls";
        public const string SwatchesUssClassName = UssClassName + "__swatches";
        public const string SwatchUssClassName = UssClassName + "__swatch";
        public const string ContinueUssClassName = UssClassName + "__continue";

        // PlayerPrefs, not the settings file: deleting settings to reset them shouldn't also replay the setup
        public const string FirstLaunchKey = "Saga.Startup.FirstLaunchDone";

        // a long hitch, like the first frames after launch, would otherwise jump a fade straight to its end
        const float MaxFrameSeconds = 0.1f;
        const float PromptPulseSpeed = 3f;
        // matches the Brightness slider on the Display page
        const float BrightnessLow = -1f;
        const float BrightnessHigh = 1f;
        const float BrightnessStep = 0.1f;
        const string BrightnessFormat = "+0.0;-0.0;0";
        // near-black in linear light, the way the scene renders them before exposure: at the right setting the first is barely visible
        static readonly float[] SwatchLinearValues = { 0.002f, 0.006f, 0.02f };

        // once per session: quitting a game back to the main menu shouldn't sit through the logos again
        public static bool HasPlayed { get; private set; }

        public static bool FirstLaunchDone => PlayerPrefs.GetInt(FirstLaunchKey, 0) == 1;

        // with domain reload off in Enter Play Mode settings, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => HasPlayed = false;

        public static bool ShouldPlay(StartupSequence sequence)
        {
            if (sequence == null || HasPlayed || sequence.cards == null || !sequence.cards.Any(IsDue)) return false;
#if UNITY_EDITOR
            if (!sequence.playInEditor) return false;
#endif
            return true;
        }

        // the editor's Saga > Debug > Reset First Launch, so first-launch cards can be seen again
        public static void ResetFirstLaunch()
        {
            PlayerPrefs.DeleteKey(FirstLaunchKey);
            PlayerPrefs.Save();
        }

        static bool HasContent(StartupSequence.Card card) =>
            card != null && (card.kind != StartupSequence.Kind.Message || card.image != null || !string.IsNullOrEmpty(card.heading) || !string.IsNullOrEmpty(card.body));

        static bool IsDue(StartupSequence.Card card) => HasContent(card) && (!card.firstLaunchOnly || !FirstLaunchDone);

        readonly StartupSequence sequence;
        readonly VisualElement card;
        readonly Image image;
        readonly Label heading;
        readonly Label body;
        readonly Label prompt;
        readonly VisualElement controls;
        readonly VisualElement swatches;
        readonly SettingsSlider brightness;
        readonly SettingsToggle subtitles;
        readonly MenuButton continueButton;
        CancellationTokenSource running;
        IDisposable pressSubscription;
        // set by any button press, cleared wherever a press from before shouldn't count
        bool pressed;
        bool continueClicked;
        bool prompting;
        float opacity;
        GameObject soundHost;
        AudioSource soundSource;
        float soundEndsAt;

        public override bool HidesScene => true;

        public StartupScreen(StartupSequence sequence) : base(CreateRoot())
        {
            this.sequence = sequence;
            card = Root.Q(className: CardUssClassName);
            image = Root.Q<Image>(className: ImageUssClassName);
            // letterboxes inside the element's box instead of stretching a logo out of proportion
            image.scaleMode = ScaleMode.ScaleToFit;
            heading = Root.Q<Label>(className: HeadingUssClassName);
            body = Root.Q<Label>(className: BodyUssClassName);
            prompt = Root.Q<Label>(className: PromptUssClassName);
            controls = Root.Q(className: ControlsUssClassName);
            swatches = Root.Q(className: SwatchesUssClassName);
            brightness = Root.Q<SettingsSlider>();
            subtitles = Root.Q<SettingsToggle>();
            continueButton = Root.Q<MenuButton>(className: ContinueUssClassName);

            brightness.label = UIStrings.Get("display.brightness");
            subtitles.label = UIStrings.Get("audio.subtitles");
            continueButton.text = UIStrings.Get("menu.continue");
            // applied as the slider moves, like the Display page, so the swatches and the game both follow it
            brightness.RegisterValueChangedCallback(change =>
            {
                GameSettings.Current.Brightness = change.newValue;
                UpdateSwatches();
            });
            subtitles.RegisterValueChangedCallback(change => GameSettings.Current.Subtitles = change.newValue);
            continueButton.clicked += () => continueClicked = true;
        }

        // built in code: one card is reused for every entry, so there's no template asset to assign anywhere
        static VisualElement CreateRoot()
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            var card = Create<VisualElement>(CardUssClassName);
            card.Add(Create<Image>(ImageUssClassName));
            card.Add(Create<Label>(HeadingUssClassName));
            card.Add(Create<Label>(BodyUssClassName));

            // the setup cards' controls; built up front so the screen's constructor registers them for hover focus like any menu item
            var controls = Create<VisualElement>(ControlsUssClassName);
            var swatches = Create<VisualElement>(SwatchesUssClassName);
            foreach (var _ in SwatchLinearValues) swatches.Add(Create<VisualElement>(SwatchUssClassName));
            controls.Add(swatches);
            controls.Add(new SettingsSlider { LowValue = BrightnessLow, HighValue = BrightnessHigh, Step = BrightnessStep, Format = BrightnessFormat });
            controls.Add(new SettingsToggle());
            var continueButton = new MenuButton();
            continueButton.AddToClassList(ContinueUssClassName);
            controls.Add(continueButton);
            card.Add(controls);

            root.Add(card);
            root.Add(Create<Label>(PromptUssClassName));
            return root;
        }

        static T Create<T>(string className) where T : VisualElement, new()
        {
            var element = new T { pickingMode = PickingMode.Ignore };
            element.AddToClassList(className);
            return element;
        }

        protected override void OnOpened()
        {
            HasPlayed = true;
            // straight from the Input System, so a mouse click or any key counts, not only the UI's submit and cancel
            pressSubscription = InputSystem.onAnyButtonPress.Call(_ => pressed = true);
            running = new CancellationTokenSource();
            Run(running.Token);
        }

        protected override void OnClosed()
        {
            pressSubscription?.Dispose();
            pressSubscription = null;
            running?.Cancel();
            running?.Dispose();
            running = null;
            // a sting can outlast its card; let it finish, then clean up
            if (soundHost != null) Object.Destroy(soundHost, Mathf.Max(0f, soundEndsAt - Time.unscaledTime));
            soundHost = null;
            soundSource = null;
        }

        // Back would pop this screen mid-fade; the same press already reaches the listener above and skips the card instead
        public override bool HandleBack() => true;

        // opaque from its first frame, so the main menu pushed under it at launch is never glimpsed; it still fades out to reveal the menu
        protected override bool FadesIn => false;

        async void Run(CancellationToken token)
        {
            // decided up front: finishing the setup cards below flips it for every later launch
            bool firstLaunch = !FirstLaunchDone;
            try
            {
                SetOpacity(0f);
                await HoldAsync(sequence.leadInSeconds, false, token);
                foreach (var entry in sequence.cards)
                {
                    if (!HasContent(entry) || (entry.firstLaunchOnly && !firstLaunch)) continue;
                    await PlayAsync(entry, token);
                }
            }
            // closed from outside, e.g. the scene unloaded mid-sequence
            catch (OperationCanceledException)
            {
                return;
            }
            // only once the player got through them, so quitting during setup asks again next time
            if (firstLaunch && sequence.cards.Any(entry => entry != null && entry.firstLaunchOnly))
            {
                PlayerPrefs.SetInt(FirstLaunchKey, 1);
                PlayerPrefs.Save();
            }
            if (Stack?.Top == this) Close();
        }

        async Awaitable PlayAsync(StartupSequence.Card entry, CancellationToken token)
        {
            Root.style.backgroundColor = entry.background;
            image.image = entry.image;
            image.style.display = entry.image != null ? DisplayStyle.Flex : DisplayStyle.None;
            SetText(heading, entry.heading);
            SetText(body, entry.body);
            prompting = false;
            Focusable setting = ShowControls(entry.kind);
            if (entry.sound != null) PlaySound(entry.sound);

            bool interactive = setting != null;
            bool skippable = entry.skippable && !entry.waitForPress && !interactive;
            pressed = false;
            await FadeAsync(1f, skippable, token);

            if (interactive)
            {
                // a setting is changed with the stick and arrows, so any-button can't move on; only Continue does
                continueClicked = false;
                setting.Focus();
                while (!continueClicked) await NextFrameAsync(token);
                GameSettings.Current.Save();
                // gone before the fade-out, so a stray click can't land on a button that's leaving
                continueButton.SetEnabled(false);
            }
            else if (entry.waitForPress)
            {
                prompt.text = string.IsNullOrEmpty(entry.prompt) ? UIStrings.Get("startup.continue") : entry.prompt;
                prompting = true;
                // only presses after the text is fully up count, so mashing through the logos can't dismiss a warning unread
                pressed = false;
                while (!pressed)
                {
                    SetOpacity(opacity);
                    await NextFrameAsync(token);
                }
            }
            else if (!(skippable && pressed))
            {
                await HoldAsync(entry.holdSeconds, skippable, token);
            }

            await FadeAsync(0f, false, token);
        }

        // the setting the card is about, focused once it's up; null for a plain message
        Focusable ShowControls(StartupSequence.Kind kind)
        {
            bool isBrightness = kind == StartupSequence.Kind.Brightness;
            bool isSubtitles = kind == StartupSequence.Kind.Subtitles;
            controls.style.display = isBrightness || isSubtitles ? DisplayStyle.Flex : DisplayStyle.None;
            swatches.style.display = isBrightness ? DisplayStyle.Flex : DisplayStyle.None;
            brightness.style.display = isBrightness ? DisplayStyle.Flex : DisplayStyle.None;
            subtitles.style.display = isSubtitles ? DisplayStyle.Flex : DisplayStyle.None;
            continueButton.SetEnabled(true);

            // without notify, so loading the current value doesn't play the step sound
            brightness.SetValueWithoutNotify(GameSettings.Current.Brightness);
            subtitles.SetValueWithoutNotify(GameSettings.Current.Subtitles);
            UpdateSwatches();

            // DefaultFocus finds this class, so a click on empty space returns focus to the setting
            brightness.EnableInClassList(DefaultFocusClass, isBrightness);
            subtitles.EnableInClassList(DefaultFocusClass, isSubtitles);
            return isBrightness ? brightness : isSubtitles ? subtitles : null;
        }

        // Brightness is post-exposure on the scene, which the UI doesn't pass through, so the swatches apply the same 2^exposure themselves
        void UpdateSwatches()
        {
            float gain = Mathf.Pow(2f, GameSettings.Current.Brightness);
            for (int i = 0; i < swatches.childCount && i < SwatchLinearValues.Length; i++)
            {
                // UI colours are sRGB, so the linear value is converted the way the screen would show it
                float shown = Mathf.LinearToGammaSpace(Mathf.Clamp01(SwatchLinearValues[i] * gain));
                swatches[i].style.backgroundColor = new Color(shown, shown, shown, 1f);
            }
        }

        void PlaySound(AudioClip clip)
        {
            if (soundSource == null)
            {
                soundHost = new GameObject("StartupSound");
                soundSource = soundHost.AddComponent<AudioSource>();
                soundSource.playOnAwake = false;
                // Music, not UI: a sting is part of the score, and players often turn UI clicks right down
                soundSource.outputAudioMixerGroup = SagaAudio.Group(AudioBus.Music);
            }
            soundSource.PlayOneShot(clip);
            soundEndsAt = Mathf.Max(soundEndsAt, Time.unscaledTime + clip.length);
        }

        // from wherever the card is now, so a card skipped mid-fade-in fades out from there instead of snapping
        async Awaitable FadeAsync(float to, bool skippable, CancellationToken token)
        {
            float from = opacity;
            float duration = sequence.fadeSeconds;
            for (float elapsed = 0f; elapsed < duration; elapsed += FrameSeconds)
            {
                if (skippable && pressed) return;
                SetOpacity(Mathf.SmoothStep(from, to, elapsed / duration));
                await NextFrameAsync(token);
            }
            SetOpacity(to);
        }

        async Awaitable HoldAsync(float seconds, bool skippable, CancellationToken token)
        {
            for (float elapsed = 0f; elapsed < seconds; elapsed += FrameSeconds)
            {
                if (skippable && pressed) return;
                await NextFrameAsync(token);
            }
        }

        void SetOpacity(float value)
        {
            opacity = value;
            card.style.opacity = value;
            // sine remapped from -1..1 to the 0.4..1 band, so the prompt breathes without ever vanishing, and fades out with the card
            float pulse = Mathf.Lerp(0.4f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * PromptPulseSpeed));
            prompt.style.opacity = prompting ? value * pulse : 0f;
        }

        static void SetText(Label label, string text)
        {
            label.text = text;
            // an empty heading or body shouldn't leave its margin in the middle of the card
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // unscaled, so a paused time scale can't freeze the sequence
        static float FrameSeconds => Mathf.Min(Time.unscaledDeltaTime, MaxFrameSeconds);

        static Awaitable NextFrameAsync(CancellationToken token) => Awaitable.NextFrameAsync(token);
    }
}
