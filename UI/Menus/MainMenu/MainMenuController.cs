using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class MainMenuController : MonoBehaviour
    {
        // what the Key Bindings page rebinds; the same asset the player scripts read
        [SerializeField] InputActionAsset controls;
        [SerializeField] UIRoot uiRoot;
        [SerializeField] string title;
        // the drawer warns when it isn't in the build's scene list, where the load would fail
        [SerializeField] SceneReference newGameScene;
        [Header("Screens")]
        [SerializeField] VisualTreeAsset mainMenuTemplate;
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
        [Header("Startup")]
        [Tooltip("Logos, title cards and disclaimers shown before the main menu, once per session. Empty goes straight to the menu.")]
        [SerializeField] StartupSequence startupSequence;

        MainMenuScreen mainMenu;
        SaveSlotScreen loadScreen;
        SaveGame save;

        void Awake()
        {
            // read once up front: Continue is enabled only if a file actually loads, not merely exists
            save = SaveSlots.MostRecent();
            var settingsScreen = SettingsScreen.Create(GameSettings.Current, uiRoot, controls,
                settingsTemplate, displayTemplate, graphicsTemplate, controlsTemplate, keyBindingsMenuTemplate, keyBindingsTemplate, audioTemplate, accessibilityTemplate);
            var creditsScreen = credits != null && creditsTemplate != null ? new CreditsScreen(creditsTemplate, credits, creditsPixelsPerSecond) : null;
            loadScreen = saveSlotsTemplate != null ? new SaveSlotScreen(saveSlotsTemplate, SaveSlotScreen.Mode.Load, OnLoadSlot) : null;
            mainMenu = new MainMenuScreen(mainMenuTemplate, settingsScreen, creditsScreen, loadScreen, title, save != null, OnContinue, OnNewGame);
            // built now, invisibly, so the first open of each is as quick as the rest
            uiRoot.Screens.Prewarm(settingsScreen.AllScreens);
            uiRoot.Screens.Prewarm(new UIScreen[] { creditsScreen, loadScreen });
        }

        void Start()
        {
            // Start, not Awake: UIRoot copies its panel settings in its own Awake, and the order between the two isn't fixed
            uiRoot.Scale = GameSettings.Current.UiScale;
            uiRoot.Screens.Push(mainMenu);
            // on top of the menu, so closing it uncovers the menu with focus already on its default button
            if (StartupScreen.ShouldPlay(startupSequence)) uiRoot.Screens.Push(new StartupScreen(startupSequence));
        }

        void OnContinue()
        {
            BeginLoading();
            GameSession.Continue(save);
        }

        void OnNewGame()
        {
            BeginLoading();
            GameSession.NewGame(newGameScene.Path);
        }

        bool OnLoadSlot(string slot)
        {
            // read again rather than trusted from the list: the file could have changed since the screen opened
            var chosen = SaveGame.Load(slot);
            if (chosen == null) return false;
            BeginLoading();
            GameSession.Continue(chosen);
            return true;
        }

        // the load is async, so a second click would queue a second load on top of the first
        void BeginLoading()
        {
            mainMenu.Root.SetEnabled(false);
            loadScreen?.Root.SetEnabled(false);
        }
    }
}
