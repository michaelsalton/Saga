using System;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class PauseController : MonoBehaviour
    {
        [SerializeField] InputActionAsset controls;
        [SerializeField] UIRoot uiRoot;
        [SerializeField] SaveController saveController;
        // the drawer warns when it isn't in the build's scene list, where the load would fail
        [SerializeField] SceneReference menuScene;
        [Header("Auto Pause")]
        [SerializeField] bool pauseOnFocusLoss = true;
        // off by default: clicking the Inspector during Play takes focus too, and a menu popping up each time gets in the way
        [SerializeField] bool pauseOnFocusLossInEditor;
        [SerializeField] bool pauseOnGamepadDisconnect = true;
        [Tooltip("Adds Photo Mode to the pause menu: a free camera over the paused game, with framing and grading controls and screenshots.")]
        [SerializeField] bool photoMode = true;
        [Header("Screens")]
        [SerializeField] VisualTreeAsset pauseTemplate;
        [SerializeField] VisualTreeAsset settingsTemplate;
        [SerializeField] VisualTreeAsset displayTemplate;
        [SerializeField] VisualTreeAsset graphicsTemplate;
        [SerializeField] VisualTreeAsset controlsTemplate;
        [SerializeField] VisualTreeAsset keyBindingsMenuTemplate;
        [SerializeField] VisualTreeAsset keyBindingsTemplate;
        [SerializeField] VisualTreeAsset audioTemplate;
        [SerializeField] VisualTreeAsset accessibilityTemplate;
        [SerializeField] VisualTreeAsset saveSlotsTemplate;
        [Header("Credits")]
        [SerializeField] Credits credits;
        [SerializeField] VisualTreeAsset creditsTemplate;
        [SerializeField] float creditsPixelsPerSecond = 60f;

        InputAction pauseAction;
        PauseScreen pauseScreen;
        SaveSlotScreen loadScreen;
        // the game as it was the frame before the menu opened; a save made from the menu uses it
        Texture2D pauseThumbnail;
        bool opening;

        void Awake()
        {
            pauseAction = controls.FindAction("Player/Pause", throwIfNotFound: true);
            // a prefab can't hold a reference to the scene's save controller; without one the pause menu simply has no Save
            if (saveController == null) saveController = FindAnyObjectByType<SaveController>();

            var settingsScreen = SettingsScreen.Create(GameSettings.Current, uiRoot, controls,
                settingsTemplate, displayTemplate, graphicsTemplate, controlsTemplate, keyBindingsMenuTemplate, keyBindingsTemplate, audioTemplate, accessibilityTemplate);
            var creditsScreen = credits != null && creditsTemplate != null ? new CreditsScreen(creditsTemplate, credits, creditsPixelsPerSecond) : null;
            var saveScreen = saveController != null && saveSlotsTemplate != null ? new SaveSlotScreen(saveSlotsTemplate, SaveSlotScreen.Mode.Save, Save) : null;
            loadScreen = saveSlotsTemplate != null ? new SaveSlotScreen(saveSlotsTemplate, SaveSlotScreen.Mode.Load, Load) : null;
            pauseScreen = new PauseScreen(pauseTemplate, settingsScreen, creditsScreen, saveScreen, loadScreen, photoMode ? new PhotoModeScreen() : null, QuitToMenu);
            pauseScreen.Closed += ReleaseThumbnail;
            // built now, invisibly, so the first pause opens on the frame it was asked for instead of with a hitch
            uiRoot.Screens.Prewarm(settingsScreen.AllScreens);
            uiRoot.Screens.Prewarm(new UIScreen[] { pauseScreen, creditsScreen, saveScreen, loadScreen });
        }

        // Start, not Awake: UIRoot copies its panel settings in its own Awake, and the order between the two isn't fixed
        void Start() => uiRoot.Scale = GameSettings.Current.UiScale;

        void OnDestroy() => ReleaseThumbnail();

        bool Save(string slot) => saveController.Save(slot, pauseThumbnail);

        bool Load(string slot)
        {
            // read again rather than trusted from the list: the file could have changed since the screen opened
            var save = SaveGame.Load(slot);
            if (save == null || SceneLoader.IsLoading) return false;
            // a second click during the fade would start a second load
            loadScreen.Root.SetEnabled(false);
            // closed once the cover is opaque, like quitting: GameplaySuspension restores time scale and cursor out of sight
            GameSession.Continue(save, () => uiRoot.Screens.PopAll());
            return true;
        }

        void ReleaseThumbnail()
        {
            // a Texture2D isn't garbage collected; each pause's capture is destroyed when that pause ends
            if (pauseThumbnail != null) Destroy(pauseThumbnail);
            pauseThumbnail = null;
        }

        void QuitToMenu()
        {
            // closed once the cover is opaque: GameplaySuspension restores time scale and cursor, and an earlier close would unpause the game under the fade
            SceneLoader.Load(menuScene.Path, () => uiRoot.Screens.PopAll());
        }

        void OnEnable()
        {
            pauseAction.performed += OnPausePerformed;
            pauseAction.Enable();
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        void OnDisable()
        {
            pauseAction.performed -= OnPausePerformed;
            pauseAction.Disable();
            InputSystem.onDeviceChange -= OnDeviceChange;
        }

        void OnPausePerformed(InputAction.CallbackContext _) => OpenPause(captureThumbnail: true);

        // Unity calls this on every MonoBehaviour when the window gains or loses focus
        void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus || !pauseOnFocusLoss) return;
#if UNITY_EDITOR
            if (!pauseOnFocusLossInEditor) return;
#endif
            // no picture: with Run In Background off the player loop stops right after this, so the capture's end of frame wouldn't come until the player returns
            if (CanAutoPause()) OpenPause(captureThumbnail: false);
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!pauseOnGamepadDisconnect || device is not Gamepad) return;
            // unplugging is Removed on most platforms; Disconnected is for devices the platform keeps a slot for
            if (change != InputDeviceChange.Removed && change != InputDeviceChange.Disconnected) return;
            // a spare pad unplugged while the player is on mouse and keyboard takes nothing away from them
            if (ActiveInput.Current != InputKind.Gamepad) return;
            if (CanAutoPause()) OpenPause(captureThumbnail: true);
        }

        // only over live gameplay: an open menu is already paused, and a load or its cover has its own suspension
        bool CanAutoPause() => !opening && !uiRoot.Screens.IsBlocking && !SceneLoader.IsLoading;

        async void OpenPause(bool captureThumbnail)
        {
            // a second press during the one-frame capture would push the menu twice
            if (opening) return;
            opening = true;
            try
            {
                ReleaseThumbnail();
                // captured before the menu exists, so the save's picture is the game, not the pause screen over it; costs one frame of delay
                if (captureThumbnail && saveController != null) pauseThumbnail = await SaveThumbnail.CaptureAsync();
            }
            // leaving Play mode during that frame; there's no menu to open anymore
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                opening = false;
            }
            uiRoot.Screens.Push(pauseScreen);
        }
    }
}
