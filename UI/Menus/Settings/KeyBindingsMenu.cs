using UnityEngine.UIElements;

namespace Saga.UI
{
    // picks which device's bindings to edit; each page is locked to one device
    public class KeyBindingsMenu : UIScreen
    {
        // opens in the middle with the categories still showing on the left
        public override bool KeepsScreenBelowShown => true;

        // opens with nothing selected, like a settings page: focus stays on the Key Bindings category beside it
        protected override Focusable DefaultFocus => null;

        public KeyBindingsMenu(VisualTreeAsset template, UIScreen keyboardMousePage, UIScreen gamepadPage) : base(template)
        {
            // only its buttons catch the mouse; clicks elsewhere go through to the categories underneath
            Root.pickingMode = PickingMode.Ignore;
            Root.Query<MenuPanel>().ForEach(panel => panel.pickingMode = PickingMode.Ignore);
            Root.Q<Button>("keyboard-mouse").clicked += () => Open(keyboardMousePage);
            Root.Q<Button>("gamepad").clicked += () => Open(gamepadPage);
            Root.Q<Button>("back").clicked += Close;
        }
    }
}
