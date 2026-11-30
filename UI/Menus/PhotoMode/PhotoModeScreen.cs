using System;
using System.Collections.Generic;
using System.IO;
using Saga.Gameplay;
using Saga.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Saga.UI
{
    // a free camera over the paused game, with framing and grading controls and a capture that leaves the UI out
    public class PhotoModeScreen : UIScreen
    {
        public const string UssClassName = "photo-mode";
        public const string HintsUssClassName = UssClassName + "__hints";
        public const string ToastUssClassName = UssClassName + "__toast";

        // above GraphicsQuality's brightness volume (1000), so photo exposure wins and adds the player's brightness back in itself
        const float VolumePriority = 1001f;
        // a full-frame sensor's height in millimetres, to turn the field of view into the lens length depth of field needs
        const float SensorHeight = 24f;
        const float ToastSeconds = 2f;
        static readonly int[] SuperSizes = { 1, 2, 4 };

        readonly MenuPanel panel;
        readonly Label hints;
        readonly Label toast;
        readonly SettingsSlider fov;
        readonly SettingsSlider roll;
        readonly SettingsSlider exposure;
        readonly SettingsSlider contrast;
        readonly SettingsSlider saturation;
        readonly SettingsSlider vignetteAmount;
        readonly SettingsToggle depthOfField;
        readonly SettingsSlider focusDistance;
        readonly SettingsSlider aperture;
        readonly SettingsSlider hour;
        readonly SettingsStepper resolution;

        Camera gameCamera;
        Camera photoCamera;
        PhotoModeCamera flyer;
        GameObject volumeObject;
        VolumeProfile profile;
        ColorAdjustments colorAdjustments;
        Vignette vignette;
        DepthOfField depth;
        // the scene's own grading when photo mode opened; the sliders add to it instead of replacing it
        float baseContrast;
        float baseSaturation;
        float baseVignette;
        SagaTimeOfDay timeOfDay;
        float hourBefore;
        bool playingBefore;
        IVisualElementScheduledItem ticker;
        bool panelVisible;
        // Back can arrive twice in one frame, from the device read below and from the UI's cancel; only the first one counts
        int modeChangedFrame = -1;
        bool capturing;

        public override bool HidesScene => false;
        public override bool BlursScene => false;

        public PhotoModeScreen() : base(CreateRoot())
        {
            panel = Root.Q<MenuPanel>();
            hints = Root.Q<Label>(className: HintsUssClassName);
            toast = Root.Q<Label>(className: ToastUssClassName);
            panel.Title = UIStrings.Get("photo.title");
            hints.text = UIStrings.Get("photo.camera_hints");

            fov = AddSlider("photo.fov", 20f, 100f, 1f, "0°", value =>
            {
                if (photoCamera != null) photoCamera.fieldOfView = value;
                ApplyDepthOfField();
            });
            fov.AddToClassList(DefaultFocusClass);
            roll = AddSlider("photo.roll", -45f, 45f, 1f, "+0°;-0°;0°", value =>
            {
                if (flyer != null) flyer.Roll = value;
            });
            exposure = AddSlider("photo.exposure", -2f, 2f, 0.1f, "+0.0;-0.0;0", _ => ApplyColor());
            contrast = AddSlider("photo.contrast", -50f, 50f, 5f, "+0;-0;0", _ => ApplyColor());
            saturation = AddSlider("photo.saturation", -100f, 50f, 5f, "+0;-0;0", _ => ApplyColor());
            vignetteAmount = AddSlider("photo.vignette", 0f, 0.6f, 0.05f, "0%", _ => ApplyColor());
            depthOfField = new SettingsToggle(UIStrings.Get("photo.depth_of_field"));
            depthOfField.RegisterValueChangedCallback(_ => ApplyDepthOfField());
            AddItem(depthOfField);
            focusDistance = AddSlider("photo.focus_distance", 0.3f, 30f, 0.1f, "0.0 m", _ => ApplyDepthOfField());
            aperture = AddSlider("photo.aperture", 1.4f, 16f, 0.1f, "'f/'0.0", _ => ApplyDepthOfField());
            hour = AddSlider("photo.time_of_day", 0f, 24f, 0.25f, "0.00 h", value =>
            {
                if (timeOfDay != null) timeOfDay.Hour = value;
            });
            resolution = new SettingsStepper(UIStrings.Get("photo.resolution")) { Choices = new List<string> { "1x", "2x", "4x" } };
            AddItem(resolution);

            AddButton("photo.take", TakePhoto);
            AddButton("photo.hide_panel", () => SetPanelVisible(false));
            // a folder to open only exists on a desktop; consoles keep captures their own way
            if (SystemInfo.deviceType == DeviceType.Desktop) AddButton("photo.open_folder", OpenFolder);
            AddButton("common.back", Close).Cue = UICue.Back;
        }

        static VisualElement CreateRoot()
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            root.Add(new MenuPanel());
            var hints = new Label { pickingMode = PickingMode.Ignore };
            hints.AddToClassList(HintsUssClassName);
            root.Add(hints);
            var toast = new Label { pickingMode = PickingMode.Ignore };
            toast.AddToClassList(ToastUssClassName);
            root.Add(toast);
            return root;
        }

        SettingsSlider AddSlider(string labelKey, float low, float high, float step, string format, Action<float> changed)
        {
            var slider = new SettingsSlider(UIStrings.Get(labelKey)) { LowValue = low, HighValue = high, Step = step, Format = format };
            slider.RegisterValueChangedCallback(change => changed(change.newValue));
            AddItem(slider);
            return slider;
        }

        MenuButton AddButton(string labelKey, Action clicked)
        {
            var button = new MenuButton { text = UIStrings.Get(labelKey) };
            button.clicked += clicked;
            AddItem(button);
            return button;
        }

        // built after the base constructor looked for menu items, so each one registers its own hover-to-focus
        void AddItem(VisualElement item)
        {
            panel.Add(item);
            RegisterMenuItem(item);
        }

        protected override void OnOpened()
        {
            BeginCamera();
            BeginGrading();
            BeginTimeOfDay();

            // every open starts from a neutral picture, not the last visit's settings
            fov.SetValueWithoutNotify(photoCamera != null ? photoCamera.fieldOfView : 60f);
            roll.SetValueWithoutNotify(0f);
            exposure.SetValueWithoutNotify(0f);
            contrast.SetValueWithoutNotify(0f);
            saturation.SetValueWithoutNotify(0f);
            vignetteAmount.SetValueWithoutNotify(0f);
            depthOfField.SetValueWithoutNotify(false);
            focusDistance.SetValueWithoutNotify(5f);
            aperture.SetValueWithoutNotify(2.8f);
            resolution.SetValueWithoutNotify(0);
            ApplyColor();
            ApplyDepthOfField();

            toast.style.display = DisplayStyle.None;
            Root.style.visibility = Visibility.Visible;
            capturing = false;
            SetPanelVisible(true);
            ticker = Root.schedule.Execute(Tick).Every(0);
        }

        protected override void OnClosed()
        {
            ticker?.Pause();
            ticker = null;
            if (gameCamera != null) gameCamera.enabled = true;
            if (photoCamera != null) Object.Destroy(photoCamera.gameObject);
            if (volumeObject != null) Object.Destroy(volumeObject);
            if (profile != null) Object.Destroy(profile);
            if (timeOfDay != null)
            {
                // the time of day was for the picture; the game goes back to the hour it paused at
                timeOfDay.Hour = hourBefore;
                timeOfDay.Playing = playingBefore;
            }
            gameCamera = null;
            photoCamera = null;
            flyer = null;
            timeOfDay = null;
        }

        // Back from camera mode brings the panel back instead of leaving photo mode
        public override bool HandleBack()
        {
            if (Time.frameCount == modeChangedFrame) return true;
            if (panelVisible) return false;
            SetPanelVisible(true);
            return true;
        }

        // a camera of its own, so nothing that drives the gameplay camera (look, head bob, camera modes) fights the photo camera
        void BeginCamera()
        {
            gameCamera = Camera.main;
            if (gameCamera == null) gameCamera = Object.FindAnyObjectByType<Camera>();
            if (gameCamera == null) return;

            var rig = new GameObject("Photo Mode Camera");
            photoCamera = rig.AddComponent<Camera>();
            // field of view, clipping, culling, clear flags, and the transform
            photoCamera.CopyFrom(gameCamera);
            // the URP settings (renderer, post-processing, anti-aliasing, volume mask) are their own component; copied field by field through JSON
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(gameCamera.GetUniversalAdditionalCameraData()), photoCamera.GetUniversalAdditionalCameraData());
            flyer = rig.AddComponent<PhotoModeCamera>();
            flyer.Begin(gameCamera.transform.position, gameCamera.transform.rotation);
            // the Camera component only: its AudioListener stays where the game expects it
            gameCamera.enabled = false;
        }

        // built in memory like the brightness volume, so no profile asset in the project ever gets edited
        void BeginGrading()
        {
            // read before this volume exists, so it's the scene's grading alone
            var stack = VolumeManager.instance.stack;
            var sceneColor = stack.GetComponent<ColorAdjustments>();
            var sceneVignette = stack.GetComponent<Vignette>();
            baseContrast = sceneColor != null ? sceneColor.contrast.value : 0f;
            baseSaturation = sceneColor != null ? sceneColor.saturation.value : 0f;
            baseVignette = sceneVignette != null ? sceneVignette.intensity.value : 0f;

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            colorAdjustments = profile.Add<ColorAdjustments>();
            colorAdjustments.postExposure.overrideState = true;
            colorAdjustments.contrast.overrideState = true;
            colorAdjustments.saturation.overrideState = true;
            vignette = profile.Add<Vignette>();
            vignette.intensity.overrideState = true;
            depth = profile.Add<DepthOfField>();
            depth.focusDistance.overrideState = true;
            depth.aperture.overrideState = true;
            depth.focalLength.overrideState = true;
            depth.mode.value = DepthOfFieldMode.Bokeh;

            volumeObject = new GameObject("Photo Mode Volume");
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = VolumePriority;
            volume.sharedProfile = profile;
        }

        void BeginTimeOfDay()
        {
            timeOfDay = Object.FindAnyObjectByType<SagaTimeOfDay>();
            hour.style.display = timeOfDay != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (timeOfDay == null) return;
            hourBefore = timeOfDay.Hour;
            playingBefore = timeOfDay.Playing;
            // held still, so the light doesn't move between framing a shot and taking it
            timeOfDay.Playing = false;
            hour.SetValueWithoutNotify(hourBefore);
        }

        void ApplyColor()
        {
            if (colorAdjustments == null) return;
            // this volume outranks the brightness one, so the player's brightness is added back here
            colorAdjustments.postExposure.value = GameSettings.Current.Brightness + exposure.value;
            colorAdjustments.contrast.value = Mathf.Clamp(baseContrast + contrast.value, -100f, 100f);
            colorAdjustments.saturation.value = Mathf.Clamp(baseSaturation + saturation.value, -100f, 100f);
            vignette.intensity.value = Mathf.Clamp01(baseVignette + vignetteAmount.value);
        }

        void ApplyDepthOfField()
        {
            if (depth == null) return;
            bool on = depthOfField.value;
            // off leaves the scene's own depth of field, if it has one, alone
            depth.mode.overrideState = on;
            focusDistance.SetEnabled(on);
            aperture.SetEnabled(on);
            depth.focusDistance.value = focusDistance.value;
            depth.aperture.value = aperture.value;
            // the lens a real camera would need for this field of view, so the blur matches the framing
            float halfFov = Mathf.Max(1f, fov.value) * 0.5f * Mathf.Deg2Rad;
            depth.focalLength.value = Mathf.Clamp(SensorHeight * 0.5f / Mathf.Tan(halfFov), 1f, 300f);
        }

        void SetPanelVisible(bool visible)
        {
            panelVisible = visible;
            modeChangedFrame = Time.frameCount;
            panel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            hints.style.display = visible ? DisplayStyle.None : DisplayStyle.Flex;
            if (flyer != null) flyer.Controllable = !visible;
            if (visible) Root.schedule.Execute(() => fov.Focus());
            // the sticks fly the camera now, so nothing in the hidden panel should be listening to them
            else (Root.focusController?.focusedElement as VisualElement)?.Blur();
        }

        // device reads, not input actions: photo mode's keys are fixed, and the UI's actions are busy with the panel
        void Tick()
        {
            if (capturing || Stack?.Top != this) return;
            var keyboard = Keyboard.current;
            var gamepad = Gamepad.current;
            bool toggle = (keyboard != null && keyboard.tabKey.wasPressedThisFrame) || (gamepad != null && gamepad.buttonNorth.wasPressedThisFrame);
            if (toggle && Time.frameCount != modeChangedFrame)
            {
                SetPanelVisible(!panelVisible);
                return;
            }
            if (panelVisible) return;

            bool back = (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || (gamepad != null && gamepad.buttonEast.wasPressedThisFrame);
            if (back && Time.frameCount != modeChangedFrame)
            {
                SetPanelVisible(true);
                return;
            }
            bool shoot = (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
            if (shoot) TakePhoto();
        }

        async void TakePhoto()
        {
            if (capturing) return;
            capturing = true;
            // hidden, not removed, so the layout doesn't shift when it comes back
            Root.style.visibility = Visibility.Hidden;
            try
            {
                // one frame drawn without the UI before the capture is requested
                await Awaitable.NextFrameAsync();
                string path = NextPhotoPath();
                // written at the end of this frame; superSize renders at a multiple of the screen, which also smooths edges
                ScreenCapture.CaptureScreenshot(path, SuperSizes[Mathf.Clamp(resolution.value, 0, SuperSizes.Length - 1)]);
                await Awaitable.EndOfFrameAsync();
                await Awaitable.NextFrameAsync();
                ShowToast(UIStrings.Get("photo.saved"));
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[PhotoMode] Couldn't save the photo: {exception.Message}");
            }
            finally
            {
                Root.style.visibility = Visibility.Visible;
                capturing = false;
            }
        }

        void ShowToast(string text)
        {
            toast.text = text;
            toast.style.display = DisplayStyle.Flex;
            Root.schedule.Execute(() => toast.style.display = DisplayStyle.None).StartingIn((long)(ToastSeconds * 1000f));
        }

        static string PhotoFolder => Path.Combine(Application.persistentDataPath, "Photos");

        static string NextPhotoPath()
        {
            Directory.CreateDirectory(PhotoFolder);
            string stem = Path.Combine(PhotoFolder, $"Photo_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}");
            // two shots in the same second get a counter instead of overwriting each other
            string path = stem + ".png";
            for (int i = 2; File.Exists(path); i++) path = $"{stem}_{i}.png";
            return path;
        }

        static void OpenFolder()
        {
            Directory.CreateDirectory(PhotoFolder);
            // a file URI, not a bare path, as BuildInfo does for the log folder: the OS opens it in Explorer or Finder
            Application.OpenURL(new Uri(PhotoFolder + Path.DirectorySeparatorChar).AbsoluteUri);
        }
    }
}
