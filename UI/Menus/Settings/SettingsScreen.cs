using Saga.Gameplay;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class SettingsScreen : UIScreen
    {
        public SettingsScreen(VisualTreeAsset template, UIScreen display, UIScreen graphics, UIScreen controls, UIScreen keyBindings, UIScreen audio) : base(template)
        {
            Root.Q<Button>("display").clicked += () => Open(display);
            Root.Q<Button>("graphics").clicked += () => Open(graphics);
            Root.Q<Button>("controls").clicked += () => Open(controls);
            // no action asset to rebind, no page; the button goes rather than opening nothing
            var keyBindingsButton = Root.Q<Button>("key-bindings");
            if (keyBindings != null) keyBindingsButton.clicked += () => Open(keyBindings);
            else keyBindingsButton.style.display = DisplayStyle.None;
            Root.Q<Button>("audio").clicked += () => Open(audio);
            // where Player.log is, so a bug report can come with one; hidden where there's no file or no file browser
            var logsButton = Root.Q<Button>("open-logs");
            if (logsButton != null && BuildInfo.CanOpenLogFolder) logsButton.clicked += BuildInfo.OpenLogFolder;
            else if (logsButton != null) logsButton.style.display = DisplayStyle.None;
            Root.Q<Button>("back").clicked += Close;
        }

        // one builder for every menu that offers settings, so the pause and main menus can't drift apart
        public static SettingsScreen Create(GameSettings settings, UIRoot uiRoot, InputActionAsset controls, VisualTreeAsset settingsTemplate,
            VisualTreeAsset displayTemplate, VisualTreeAsset graphicsTemplate, VisualTreeAsset controlsTemplate,
            VisualTreeAsset keyBindingsMenuTemplate, VisualTreeAsset keyBindingsTemplate, VisualTreeAsset audioTemplate)
        {
            var displayPage = new SettingsPage(displayTemplate, new DisplaySettingsViewModel(settings), settings, defaults =>
            {
                settings.WindowMode = defaults.WindowMode;
                settings.Resolution = defaults.Resolution;
                settings.VerticalSync = defaults.VerticalSync;
                settings.MaxFrameRate = defaults.MaxFrameRate;
                settings.Brightness = defaults.Brightness;
                settings.UiScale = defaults.UiScale;
            });
            // rescaling the panel mid-drag would move the slider out from under the cursor, so it applies on leaving the page
            displayPage.Closed += () => uiRoot.Scale = settings.UiScale;

            var graphicsPage = new SettingsPage(graphicsTemplate, settings, settings, defaults =>
            {
                settings.TextureQuality = defaults.TextureQuality;
                settings.ShadowQuality = defaults.ShadowQuality;
                settings.AmbientOcclusion = defaults.AmbientOcclusion;
                settings.FieldOfView = defaults.FieldOfView;
                settings.RenderScale = defaults.RenderScale;
                settings.Upscaler = defaults.Upscaler;
            });
            // the element's own data source wins over the page's for its bindings; the rest of the page still binds to settings
            graphicsPage.Root.Q<SettingsStepper>("upscaler").dataSource = new UpscalerViewModel(settings);

            var controlsPage = new SettingsPage(controlsTemplate, settings, settings, defaults =>
            {
                settings.MouseSensitivity = defaults.MouseSensitivity;
                settings.StickSensitivity = defaults.StickSensitivity;
                settings.InvertY = defaults.InvertY;
                settings.CrouchMode = defaults.CrouchMode;
                settings.SprintMode = defaults.SprintMode;
                settings.Vibration = defaults.Vibration;
                settings.HeadBob = defaults.HeadBob;
                settings.IdleSway = defaults.IdleSway;
            });

            UIScreen keyBindingsMenu = null;
            if (controls != null && keyBindingsTemplate != null && keyBindingsMenuTemplate != null)
            {
                var keyboardMousePage = new KeyBindingsPage(keyBindingsTemplate, settings, controls, InputKind.KeyboardMouse, "bindings.keyboard_mouse");
                var gamepadPage = new KeyBindingsPage(keyBindingsTemplate, settings, controls, InputKind.Gamepad, "bindings.gamepad");
                keyBindingsMenu = new KeyBindingsMenu(keyBindingsMenuTemplate, keyboardMousePage, gamepadPage);
            }

            var audioPage = new SettingsPage(audioTemplate, settings, settings, defaults =>
            {
                settings.MasterVolume = defaults.MasterVolume;
                settings.MusicVolume = defaults.MusicVolume;
                settings.SfxVolume = defaults.SfxVolume;
                settings.VoiceVolume = defaults.VoiceVolume;
                settings.UiVolume = defaults.UiVolume;
                settings.Subtitles = defaults.Subtitles;
                settings.SoundCaptions = defaults.SoundCaptions;
                settings.CaptionSize = defaults.CaptionSize;
            });

            return new SettingsScreen(settingsTemplate, displayPage, graphicsPage, controlsPage, keyBindingsMenu, audioPage);
        }
    }
}
