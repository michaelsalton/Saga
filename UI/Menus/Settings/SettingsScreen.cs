using Saga.Gameplay;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class SettingsScreen : UIScreen
    {
        // this screen and every page under it, for prewarming; entries are null for pages this build doesn't have, e.g. key bindings without an action asset
        public IReadOnlyList<UIScreen> AllScreens { get; private set; } = System.Array.Empty<UIScreen>();

        // on the category whose page is showing in the middle
        const string OpenCategoryClass = "settings-home__category--open";

        Button openCategory;

        // the categories down the left; each opens its page in the middle (the pages KeepsScreenBelowShown), and the description panel goes on the right
        public SettingsScreen(VisualTreeAsset template, UIScreen display, UIScreen graphics, UIScreen controls, UIScreen keyBindings, UIScreen audio, UIScreen accessibility) : base(template)
        {
            BindCategory("display", display);
            BindCategory("graphics", graphics);
            BindCategory("controls", controls);
            // no action asset to rebind, no page; the button goes rather than opening nothing
            BindCategory("key-bindings", keyBindings);
            BindCategory("audio", audio);
            // null when the menu that builds settings has no Accessibility layout assigned
            BindCategory("accessibility", accessibility);
            // where Player.log is, so a bug report can come with one; hidden where there's no file or no file browser
            var logsButton = Root.Q<Button>("open-logs");
            if (logsButton != null && BuildInfo.CanOpenLogFolder) logsButton.clicked += BuildInfo.OpenLogFolder;
            else if (logsButton != null) logsButton.style.display = DisplayStyle.None;
            // the only Back on screen while a page is open, so it steps back one level, as Cancel does: out of the page first, then out of settings
            Root.Q<Button>("back").clicked += StepBack;
        }

        void StepBack()
        {
            var top = Stack?.Top;
            if (top == null) return;
            if (top == this)
            {
                Close();
                return;
            }
            // a page busy with input, e.g. a rebind in progress, keeps Back for itself
            if (!top.HandleBack()) Stack.Pop();
        }

        void BindCategory(string name, UIScreen page)
        {
            var button = Root.Q<Button>(name);
            if (page == null)
            {
                button.style.display = DisplayStyle.None;
                return;
            }
            button.AddToClassList("settings-home__category");
            // the arrow beside the open category: a square turned 45 degrees, half of it clipped away
            var clip = new VisualElement { pickingMode = PickingMode.Ignore };
            clip.AddToClassList("settings-home__arrow");
            var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("settings-home__arrow-shape");
            clip.Add(arrow);
            button.Add(clip);
            button.clicked += () => OpenCategory(page, button);
            // backing out of the page, or switching to another, takes the mark off
            page.Closed += () =>
            {
                if (openCategory != button) return;
                button.RemoveFromClassList(OpenCategoryClass);
                openCategory = null;
            };
        }

        // a page may already be open beside the list (clicked with the mouse, or reached with the stick): it closes first, the way Back would,
        // so one busy with input, e.g. a rebind in progress, keeps the switch waiting until that's done
        void OpenCategory(UIScreen page, Button button)
        {
            if (Stack == null) return;
            while (Stack.Top != this)
            {
                var top = Stack.Top;
                if (top == null) return;
                // already open: the key bindings menu, say, with nothing above it
                if (top == page) return;
                if (top.HandleBack()) return;
                Stack.Pop();
            }
            openCategory = button;
            button.AddToClassList(OpenCategoryClass);
            Open(page);
        }

        // one builder for every menu that offers settings, so the pause and main menus can't drift apart
        public static SettingsScreen Create(GameSettings settings, UIRoot uiRoot, InputActionAsset controls, VisualTreeAsset settingsTemplate,
            VisualTreeAsset displayTemplate, VisualTreeAsset graphicsTemplate, VisualTreeAsset controlsTemplate,
            VisualTreeAsset keyBindingsMenuTemplate, VisualTreeAsset keyBindingsTemplate, VisualTreeAsset audioTemplate, VisualTreeAsset accessibilityTemplate)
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
            });

            UIScreen keyBindingsMenu = null;
            KeyBindingsPage keyboardMousePage = null;
            KeyBindingsPage gamepadPage = null;
            if (controls != null && keyBindingsTemplate != null && keyBindingsMenuTemplate != null)
            {
                keyboardMousePage = new KeyBindingsPage(keyBindingsTemplate, settings, controls, InputKind.KeyboardMouse, "bindings.keyboard_mouse");
                gamepadPage = new KeyBindingsPage(keyBindingsTemplate, settings, controls, InputKind.Gamepad, "bindings.gamepad");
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

            // the language, colour filter, flashing and camera-motion settings, gathered from Display and Controls
            SettingsPage accessibilityPage = null;
            if (accessibilityTemplate != null)
            {
                accessibilityPage = new SettingsPage(accessibilityTemplate, settings, settings, defaults =>
                {
                    settings.Language = defaults.Language;
                    settings.ColorFilter = defaults.ColorFilter;
                    settings.ColorFilterStrength = defaults.ColorFilterStrength;
                    settings.ReduceFlashing = defaults.ReduceFlashing;
                    settings.HeadBob = defaults.HeadBob;
                    settings.IdleSway = defaults.IdleSway;
                });
                // the stepper's choices are the locales this build ships, which GameSettings doesn't know; the rest of the page still binds to settings.
                // the language applies as soon as it's stepped to, so the page relabels itself in the language being tried
                accessibilityPage.Root.Q<SettingsStepper>("language").dataSource = new LanguageViewModel(settings);
            }

            var settingsScreen = new SettingsScreen(settingsTemplate, displayPage, graphicsPage, controlsPage, keyBindingsMenu, audioPage, accessibilityPage);
            settingsScreen.AllScreens = new UIScreen[] { settingsScreen, displayPage, graphicsPage, controlsPage, keyBindingsMenu, keyboardMousePage, gamepadPage, audioPage, accessibilityPage };
            return settingsScreen;
        }
    }
}
