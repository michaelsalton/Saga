using UnityEngine.UIElements;

namespace Saga.UI
{
    // picks which device's bindings to edit; each page is locked to one device
    public class KeyBindingsMenu : UIScreen
    {
        public KeyBindingsMenu(VisualTreeAsset template, UIScreen keyboardMousePage, UIScreen gamepadPage) : base(template)
        {
            Root.Q<Button>("keyboard-mouse").clicked += () => Open(keyboardMousePage);
            Root.Q<Button>("gamepad").clicked += () => Open(gamepadPage);
            Root.Q<Button>("back").clicked += Close;
        }
    }
}
