using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Saga.Audio;
using Saga.Rendering;
using Unity.Properties;
using Unity.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.Gameplay
{
    // the settings stepper's index, so this order is the order of its options
    public enum PressMode { Hold, Toggle }

    [Serializable]
    public class GameSettings : INotifyBindablePropertyChanged
    {
        static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");

        static GameSettings current;
        // loads on first read too: a recompile mid-play wipes statics and doesn't rerun LoadAtStartup
        public static GameSettings Current => current ??= LoadAndApply();

        [SerializeField] FullScreenMode windowMode;
        [SerializeField] Vector2Int resolution;
        [SerializeField] bool verticalSync;
        // 0 means uncapped
        [SerializeField] int maxFrameRate;
        // exposure in stops: +1 doubles the light reaching the image, -1 halves it
        [SerializeField] float brightness;
        // multiplier on the size of every UI element
        [SerializeField] float uiScale = 1f;
        // 0 Off, 1 Protanopia, 2 Deuteranopia, 3 Tritanopia, as ColorVisionMode; an int for the stepper-binding reason below
        [SerializeField] int colorFilter;
        // 0..1 between the untouched image and the full correction
        [SerializeField] float colorFilterStrength = 1f;
        // flashing lights and camera jolts are toned down; effects that flash or shake read it
        [SerializeField] bool reduceFlashing;
        // tiers, 0 Low to 3 Ultra; ints rather than an enum because binding can't convert enum to the stepper's index
        [SerializeField] int textureQuality = 3;
        [SerializeField] int shadowQuality = 2;
        [SerializeField] bool ambientOcclusion = true;
        [SerializeField] float fieldOfView = 75f;
        // 0.5..1 of the output resolution; the main control for a GPU that can't keep up
        [SerializeField] float renderScale = 1f;
        // 0 Bilinear, 1 FSR 1, 2 STP; Bilinear at full scale is the authored look, untouched
        [SerializeField] int upscaler;
        [SerializeField] bool headBob = true;
        [SerializeField] bool idleSway = true;
        // degrees per pixel of mouse travel
        [SerializeField] float mouseSensitivity = 0.1f;
        // degrees per second at full stick deflection
        [SerializeField] float stickSensitivity = 180f;
        [SerializeField] bool invertY;
        // 0 Hold, 1 Toggle; ints for the same stepper-binding reason as the quality tiers
        [SerializeField] int crouchMode = (int)PressMode.Toggle;
        [SerializeField] int sprintMode = (int)PressMode.Toggle;
        // gamepad rumble; read every frame by Rumble, so switching it off stops a shake already running
        [SerializeField] bool vibration = true;
        // linear 0..1 as the sliders report it; SagaAudio converts to decibels for the mixer
        [SerializeField] float masterVolume = 1f;
        [SerializeField] float musicVolume = 1f;
        [SerializeField] float sfxVolume = 1f;
        [SerializeField] float voiceVolume = 1f;
        [SerializeField] float uiVolume = 1f;
        // on by default: a player who can't hear the dialogue may not be able to find the setting that would show it
        [SerializeField] bool subtitles = true;
        // descriptions of meaningful sounds; off by default, since most hearing players find them noisy
        [SerializeField] bool soundCaptions;
        // 0 Small to 3 Extra Large; an int for the same stepper-binding reason as the quality tiers
        [SerializeField] int captionSize = 1;
        // the Input System's own override JSON; empty means every binding is as authored
        [SerializeField] string bindingOverrides = "";
        // a locale code like "fr-CA"; empty follows the Localization settings' startup choice (the system language, or the project default)
        [SerializeField] string language = "";

        public event EventHandler<BindablePropertyChangedEventArgs> propertyChanged;
        // same notification as propertyChanged, without pulling UI Toolkit types into gameplay code
        public event Action<string> Changed;

        [CreateProperty]
        public FullScreenMode WindowMode
        {
            get => windowMode;
            set { if (Set(ref windowMode, value)) ApplyDisplayMode(); }
        }

        [CreateProperty]
        public Vector2Int Resolution
        {
            get => resolution;
            set { if (Set(ref resolution, value)) ApplyDisplayMode(); }
        }

        [CreateProperty]
        public bool VerticalSync
        {
            get => verticalSync;
            set { if (Set(ref verticalSync, value)) ApplyVerticalSync(); }
        }

        [CreateProperty]
        public int MaxFrameRate
        {
            get => maxFrameRate;
            set { if (Set(ref maxFrameRate, value)) ApplyFrameRate(); }
        }

        [CreateProperty]
        public float Brightness
        {
            get => brightness;
            set { if (Set(ref brightness, value)) GraphicsQuality.ApplyBrightness(brightness); }
        }

        [CreateProperty]
        public int ColorFilter
        {
            get => colorFilter;
            set { if (Set(ref colorFilter, value)) ApplyColorFilter(); }
        }

        [CreateProperty]
        public float ColorFilterStrength
        {
            get => colorFilterStrength;
            set { if (Set(ref colorFilterStrength, value)) ApplyColorFilter(); }
        }

        // stored here, read by the effects themselves (LandingDip, and any flash or shake a game adds)
        [CreateProperty]
        public bool ReduceFlashing
        {
            get => reduceFlashing;
            set => Set(ref reduceFlashing, value);
        }

        // stored here, applied by the UI: the panel it scales belongs to the UI layer
        [CreateProperty]
        public float UiScale
        {
            get => uiScale;
            set => Set(ref uiScale, value);
        }

        [CreateProperty]
        public int TextureQuality
        {
            get => textureQuality;
            set { if (Set(ref textureQuality, value)) GraphicsQuality.ApplyTextureQuality(textureQuality); }
        }

        [CreateProperty]
        public int ShadowQuality
        {
            get => shadowQuality;
            set { if (Set(ref shadowQuality, value)) GraphicsQuality.ApplyShadowQuality(shadowQuality); }
        }

        [CreateProperty]
        public bool AmbientOcclusion
        {
            get => ambientOcclusion;
            set { if (Set(ref ambientOcclusion, value)) GraphicsQuality.ApplyAmbientOcclusion(ambientOcclusion); }
        }

        [CreateProperty]
        public float FieldOfView
        {
            get => fieldOfView;
            set => Set(ref fieldOfView, value);
        }

        [CreateProperty]
        public float RenderScale
        {
            get => renderScale;
            set { if (Set(ref renderScale, value)) GraphicsQuality.ApplyRenderScale(renderScale); }
        }

        [CreateProperty]
        public int Upscaler
        {
            get => upscaler;
            set { if (Set(ref upscaler, value)) GraphicsQuality.ApplyUpscaler(upscaler); }
        }

        [CreateProperty]
        public bool HeadBob
        {
            get => headBob;
            set => Set(ref headBob, value);
        }

        [CreateProperty]
        public bool IdleSway
        {
            get => idleSway;
            set => Set(ref idleSway, value);
        }

        [CreateProperty]
        public float MouseSensitivity
        {
            get => mouseSensitivity;
            set => Set(ref mouseSensitivity, value);
        }

        [CreateProperty]
        public float StickSensitivity
        {
            get => stickSensitivity;
            set => Set(ref stickSensitivity, value);
        }

        [CreateProperty]
        public bool InvertY
        {
            get => invertY;
            set => Set(ref invertY, value);
        }

        [CreateProperty]
        public int CrouchMode
        {
            get => crouchMode;
            set => Set(ref crouchMode, value);
        }

        [CreateProperty]
        public int SprintMode
        {
            get => sprintMode;
            set => Set(ref sprintMode, value);
        }

        [CreateProperty]
        public bool Vibration
        {
            get => vibration;
            set => Set(ref vibration, value);
        }

        [CreateProperty]
        public float MasterVolume
        {
            get => masterVolume;
            set { if (Set(ref masterVolume, value)) SagaAudio.SetVolume(AudioBus.Master, masterVolume); }
        }

        [CreateProperty]
        public float MusicVolume
        {
            get => musicVolume;
            set { if (Set(ref musicVolume, value)) SagaAudio.SetVolume(AudioBus.Music, musicVolume); }
        }

        [CreateProperty]
        public float SfxVolume
        {
            get => sfxVolume;
            set { if (Set(ref sfxVolume, value)) SagaAudio.SetVolume(AudioBus.Sfx, sfxVolume); }
        }

        [CreateProperty]
        public float VoiceVolume
        {
            get => voiceVolume;
            set { if (Set(ref voiceVolume, value)) SagaAudio.SetVolume(AudioBus.Voice, voiceVolume); }
        }

        [CreateProperty]
        public float UiVolume
        {
            get => uiVolume;
            set { if (Set(ref uiVolume, value)) SagaAudio.SetVolume(AudioBus.Ui, uiVolume); }
        }

        // the three caption settings are stored here and read by the caption HUD
        [CreateProperty]
        public bool Subtitles
        {
            get => subtitles;
            set => Set(ref subtitles, value);
        }

        [CreateProperty]
        public bool SoundCaptions
        {
            get => soundCaptions;
            set => Set(ref soundCaptions, value);
        }

        [CreateProperty]
        public int CaptionSize
        {
            get => captionSize;
            set => Set(ref captionSize, value);
        }

        // stored here, applied by the menu: the action asset belongs to whoever references it
        [CreateProperty]
        public string BindingOverrides
        {
            get => bindingOverrides;
            set => Set(ref bindingOverrides, value ?? "");
        }

        // applied straight away, so the menu relabels itself as the player steps through languages; Back or Discard puts the old one back
        [CreateProperty]
        public string Language
        {
            get => language;
            set { if (Set(ref language, value ?? "")) ApplyLanguage(); }
        }

        // before any scene loads, so every Awake can already read Current
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LoadAtStartup() => current = LoadAndApply();

        static GameSettings LoadAndApply()
        {
            var settings = Load();
            settings.ApplyDisplayMode();
            settings.ApplyVerticalSync();
            settings.ApplyFrameRate();
            settings.ApplyVolumes();
            GraphicsQuality.ApplyTextureQuality(settings.textureQuality);
            GraphicsQuality.ApplyShadowQuality(settings.shadowQuality);
            GraphicsQuality.ApplyAmbientOcclusion(settings.ambientOcclusion);
            GraphicsQuality.ApplyBrightness(settings.brightness);
            settings.ApplyColorFilter();
            GraphicsQuality.ApplyRenderScale(settings.renderScale);
            GraphicsQuality.ApplyUpscaler(settings.upscaler);
            settings.ApplyLanguage();
            return settings;
        }

        static GameSettings Load()
        {
            // first launch has no file, so the engine's current state becomes the defaults
            var settings = new GameSettings
            {
                windowMode = Screen.fullScreenMode,
                resolution = new Vector2Int(Screen.width, Screen.height),
                verticalSync = QualitySettings.vSyncCount > 0,
                maxFrameRate = Mathf.Max(0, Application.targetFrameRate),
            };
            if (!File.Exists(FilePath)) return settings;
            try
            {
                // overwrite, not replace: fields added after the file was written keep their defaults
                JsonUtility.FromJsonOverwrite(File.ReadAllText(FilePath), settings);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[GameSettings] Couldn't read {FilePath}, using defaults: {exception.Message}");
            }
            return settings;
        }

        // what Reset restores; display is borderless at the monitor's native size rather than whatever the window is now
        public static GameSettings CreateDefaults() => new()
        {
            windowMode = FullScreenMode.FullScreenWindow,
            resolution = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height),
            verticalSync = true,
        };

        // a JSON round trip copies the values without the event subscribers
        public GameSettings Clone() => JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(this));

        // through the setters, so each value that differs is applied to the engine and reaches the bound UI
        public void CopyFrom(GameSettings source)
        {
            WindowMode = source.windowMode;
            Resolution = source.resolution;
            VerticalSync = source.verticalSync;
            MaxFrameRate = source.maxFrameRate;
            Brightness = source.brightness;
            UiScale = source.uiScale;
            ColorFilter = source.colorFilter;
            ColorFilterStrength = source.colorFilterStrength;
            ReduceFlashing = source.reduceFlashing;
            TextureQuality = source.textureQuality;
            ShadowQuality = source.shadowQuality;
            AmbientOcclusion = source.ambientOcclusion;
            FieldOfView = source.fieldOfView;
            RenderScale = source.renderScale;
            Upscaler = source.upscaler;
            HeadBob = source.headBob;
            IdleSway = source.idleSway;
            MouseSensitivity = source.mouseSensitivity;
            StickSensitivity = source.stickSensitivity;
            InvertY = source.invertY;
            CrouchMode = source.crouchMode;
            SprintMode = source.sprintMode;
            Vibration = source.vibration;
            MasterVolume = source.masterVolume;
            MusicVolume = source.musicVolume;
            SfxVolume = source.sfxVolume;
            VoiceVolume = source.voiceVolume;
            UiVolume = source.uiVolume;
            Subtitles = source.subtitles;
            SoundCaptions = source.soundCaptions;
            CaptionSize = source.captionSize;
            BindingOverrides = source.bindingOverrides;
            Language = source.language;
        }

        public void Save()
        {
            try
            {
                // a direct write cut short by a crash would leave a truncated file, and the next launch would fall back to defaults
                AtomicFile.Write(FilePath, JsonUtility.ToJson(this, prettyPrint: true));
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[GameSettings] Couldn't write {FilePath}: {exception.Message}");
            }
        }

        // mode and size go together: switching to windowed without a size keeps the fullscreen size as the window
        void ApplyDisplayMode()
        {
            if (resolution.x <= 0 || resolution.y <= 0) return;
            Screen.SetResolution(resolution.x, resolution.y, windowMode);
        }

        void ApplyColorFilter()
        {
            ColorVision.Mode = (ColorVisionMode)Mathf.Clamp(colorFilter, 0, 3);
            ColorVision.Strength = Mathf.Clamp01(colorFilterStrength);
        }

        // the locales load asynchronously, so before they're ready this waits for them rather than finding nothing to pick
        // what Localization picked at launch, before any saved choice replaced it; an empty Language goes back to this, e.g. when Discard undoes a preview
        static Locale startupLocale;

        // with domain reload off in Enter Play Mode settings, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStartupLocale() => startupLocale = null;

        void ApplyLanguage()
        {
            // no Localization settings in the project: nothing to pick from
            if (!LocalizationSettings.HasSettings) return;
            if (LocalizationSettings.Instance.IsInitialized)
            {
                SelectLanguage();
                return;
            }
            // a static event, so the handler takes itself off after its one run instead of selecting again on every later initialization
            void OnInitialized()
            {
                LocalizationSettings.InitializationCompleted -= OnInitialized;
                SelectLanguage();
            }
            LocalizationSettings.InitializationCompleted += OnInitialized;
        }

        void SelectLanguage()
        {
            startupLocale ??= LocalizationSettings.SelectedLocale;
            // a saved code the build no longer ships is left alone, and the startup choice stands
            var locale = string.IsNullOrEmpty(language) ? startupLocale : LocalizationSettings.Instance.GetLocale(new LocaleIdentifier(language));
            if (locale != null && LocalizationSettings.SelectedLocale != locale) LocalizationSettings.SelectedLocale = locale;
        }

        void ApplyVerticalSync() => QualitySettings.vSyncCount = verticalSync ? 1 : 0;

        // -1 is Unity's "no cap"; with VSync on the display's refresh rate wins and this is ignored
        void ApplyFrameRate() => Application.targetFrameRate = maxFrameRate > 0 ? maxFrameRate : -1;

        // stored now, reaches the mixer on the first frame; SagaAudio holds it until then
        void ApplyVolumes()
        {
            SagaAudio.SetVolume(AudioBus.Master, masterVolume);
            SagaAudio.SetVolume(AudioBus.Music, musicVolume);
            SagaAudio.SetVolume(AudioBus.Sfx, sfxVolume);
            SagaAudio.SetVolume(AudioBus.Voice, voiceVolume);
            SagaAudio.SetVolume(AudioBus.Ui, uiVolume);
        }

        bool Set<T>(ref T field, T value, [CallerMemberName] string property = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            propertyChanged?.Invoke(this, new BindablePropertyChangedEventArgs(property));
            Changed?.Invoke(property);
            return true;
        }
    }
}
