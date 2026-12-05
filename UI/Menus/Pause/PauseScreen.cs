using System;
using Saga.Gameplay;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class PauseScreen : UIScreen
    {
        readonly Button loadButton;

        public PauseScreen(VisualTreeAsset template, UIScreen settingsScreen, UIScreen creditsScreen, UIScreen saveScreen, UIScreen loadScreen, UIScreen photoScreen, Action quitToMenu) : base(template)
        {
            Root.Q<Button>("resume").clicked += Close;
            // the bottom bar's Back for the mouse; Cancel already closes the screen through the stack, so the action doesn't trigger on input
            Root.Q<Button>("back").clicked += Close;
            // no save controller or template, no slot screen; the button goes rather than opening nothing
            var saveButton = Root.Q<Button>("save");
            if (saveScreen != null) saveButton.clicked += () => Open(saveScreen);
            else saveButton.style.display = DisplayStyle.None;
            loadButton = Root.Q<Button>("load");
            if (loadScreen != null) loadButton.clicked += () => Open(loadScreen);
            else loadButton.style.display = DisplayStyle.None;
            // turned off on the PauseController, no photo mode; the button goes rather than opening nothing
            var photoButton = Root.Q<Button>("photo");
            if (photoScreen != null) photoButton.clicked += () => Open(photoScreen);
            else photoButton.style.display = DisplayStyle.None;
            Root.Q<Button>("settings").clicked += () => Open(settingsScreen);
            // no credits asset, no screen; the button goes rather than opening nothing
            var creditsButton = Root.Q<Button>("credits");
            if (creditsScreen != null) creditsButton.clicked += () => Open(creditsScreen);
            else creditsButton.style.display = DisplayStyle.None;
            var confirm = new ConfirmScreen();
            Root.Q<Button>("quit").clicked += () =>
            {
                // nothing tracks whether the game changed since the last save, so it always asks
                confirm.Ask(UIStrings.Get("pause.quit_confirm_title"), UIStrings.Get("pause.quit_confirm_body"), UIStrings.Get("menu.quit"), quitToMenu);
                Open(confirm);
            };
        }

        // checked per pause, not once: an autosave or a save from this menu can create the first file mid-session
        protected override void OnOpened() => loadButton.SetEnabled(SaveSlots.MostRecent() != null);
    }
}
