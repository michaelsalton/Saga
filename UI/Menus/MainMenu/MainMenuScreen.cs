using System;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class MainMenuScreen : UIScreen
    {
        readonly Button continueButton;
        readonly Button newGameButton;

        // a disabled button can't take focus, so with no save the menu opens on New Game
        protected override Focusable DefaultFocus => continueButton.enabledSelf ? continueButton : newGameButton;

        public MainMenuScreen(VisualTreeAsset template, UIScreen settingsScreen, UIScreen creditsScreen, UIScreen loadScreen, string title, bool hasSave, Action onContinue, Action onNewGame) : base(template)
        {
            Root.Q<MenuPanel>().Title = title;
            continueButton = Root.Q<Button>("continue");
            newGameButton = Root.Q<Button>("new-game");
            continueButton.SetEnabled(hasSave);
            continueButton.clicked += onContinue;
            newGameButton.clicked += onNewGame;
            // no template, no screen; the button goes rather than opening nothing
            var loadButton = Root.Q<Button>("load");
            if (loadScreen != null) loadButton.clicked += () => Open(loadScreen);
            else loadButton.style.display = DisplayStyle.None;
            loadButton.SetEnabled(hasSave);
            Root.Q<Button>("settings").clicked += () => Open(settingsScreen);
            // no credits asset, no screen; the button goes rather than opening nothing
            var creditsButton = Root.Q<Button>("credits");
            if (creditsScreen != null) creditsButton.clicked += () => Open(creditsScreen);
            else creditsButton.style.display = DisplayStyle.None;
            Root.Q<Button>("quit").clicked += Quit;
            // so a playtester's screenshot or report says which build it came from
            var versionLabel = Root.Q<Label>("version");
            if (versionLabel != null) versionLabel.text = "v" + BuildInfo.Version;
        }

        // the bottom of the stack; letting Back pop it would leave an empty screen
        public override bool HandleBack() => true;

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
