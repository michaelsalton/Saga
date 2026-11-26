using System;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // a yes/no question over the screen that asked it; built in code, so any screen can own one without a template to assign
    public class ConfirmScreen : UIScreen
    {
        public const string UssClassName = "confirm";

        readonly MenuPanel panel;
        readonly Label message;
        readonly MenuAction confirmButton;
        Action onConfirm;

        public override bool IsOverlay => true;

        public ConfirmScreen() : base(Build())
        {
            panel = Root.Q<MenuPanel>();
            message = Root.Q<Label>(className: UssClassName + "__message");
            confirmButton = Root.Q<MenuAction>("confirm");
            confirmButton.clicked += Confirm;
            Root.Q<MenuAction>("cancel").clicked += Close;
        }

        // set before opening; one instance is reused for every question its owner asks
        public void Ask(string title, string body, string confirmLabel, Action confirmed)
        {
            panel.Title = title;
            message.text = body;
            message.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
            confirmButton.LabelText = confirmLabel;
            onConfirm = confirmed;
        }

        void Confirm()
        {
            // taken before closing, so a callback that asks a new question can't have this one wipe it
            var action = onConfirm;
            onConfirm = null;
            // closed first, so the callback runs with the asking screen back on top, as if the dialog had never been there
            Close();
            action?.Invoke();
        }

        static VisualElement Build()
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            var dialog = new MenuPanel();
            var body = new Label { pickingMode = PickingMode.Ignore };
            body.AddToClassList(UssClassName + "__message");
            dialog.Add(body);
            var actions = new MenuActions();
            // the safe answer has focus, so a player mashing Submit through menus doesn't overwrite or quit by accident
            var cancel = new MenuAction { name = "cancel", Action = "UI/Cancel", InputTriggers = false, Cue = UICue.Back };
            UIStrings.Bind(cancel, nameof(MenuAction.LabelText), "common.cancel");
            cancel.AddToClassList(DefaultFocusClass);
            var confirm = new MenuAction { name = "confirm", Action = "UI/Confirm" };
            actions.Add(cancel);
            actions.Add(confirm);
            dialog.Add(actions);
            root.Add(dialog);
            return root;
        }
    }
}
