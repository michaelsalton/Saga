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
        readonly MenuAction cancelButton;
        readonly MenuButton alternativeButton;
        readonly MenuAction confirmButton;
        Action onConfirm;
        Action onAlternative;
        Action onCancel;
        IVisualElementScheduledItem countdown;
        int secondsLeft;
        Func<int, string> countdownBody;

        public override bool IsOverlay => true;

        public ConfirmScreen() : base(Build())
        {
            panel = Root.Q<MenuPanel>();
            message = Root.Q<Label>(className: UssClassName + "__message");
            cancelButton = Root.Q<MenuAction>("cancel");
            alternativeButton = Root.Q<MenuButton>("alternative");
            confirmButton = Root.Q<MenuAction>("confirm");
            confirmButton.clicked += () => Answer(onConfirm);
            alternativeButton.clicked += () => Answer(onAlternative);
            cancelButton.clicked += () => Answer(onCancel);
        }

        // set before opening; one instance is reused for every question its owner asks.
        // alternativeLabel adds a third answer between Cancel and Confirm, e.g. Discard; cancelled runs on Cancel, Back, or a countdown running out
        public void Ask(string title, string body, string confirmLabel, Action confirmed,
            string alternativeLabel = null, Action alternative = null, string cancelLabel = null, Action cancelled = null)
        {
            panel.Title = title;
            SetMessage(body);
            confirmButton.LabelText = confirmLabel;
            onConfirm = confirmed;
            onAlternative = alternative;
            onCancel = cancelled;
            alternativeButton.style.display = string.IsNullOrEmpty(alternativeLabel) ? DisplayStyle.None : DisplayStyle.Flex;
            alternativeButton.text = alternativeLabel;
            // a custom label replaces the localized Cancel; the next plain question gets the binding back
            if (string.IsNullOrEmpty(cancelLabel)) UIStrings.Bind(cancelButton, nameof(MenuAction.LabelText), "common.cancel");
            else
            {
                cancelButton.ClearBinding(nameof(MenuAction.LabelText));
                cancelButton.LabelText = cancelLabel;
            }
            countdown?.Pause();
            countdown = null;
        }

        // after Ask: rewrites the message every second with the seconds left, and answers Cancel when it reaches zero,
        // so a change that leaves the player unable to see or reach the dialog undoes itself
        public void CountDown(int seconds, Func<int, string> body)
        {
            secondsLeft = seconds;
            countdownBody = body;
            SetMessage(body(secondsLeft));
            // the scheduler runs on real time, so this keeps counting under the pause menu's time scale of 0
            countdown = Root.schedule.Execute(Tick).Every(1000).StartingIn(1000);
        }

        // Back is the Cancel answer, so a countdown's revert also runs when the player backs out
        public override bool HandleBack()
        {
            UICueEvent.Send(Root, UICue.Back);
            Answer(onCancel);
            return true;
        }

        void Tick()
        {
            secondsLeft--;
            if (secondsLeft > 0)
            {
                SetMessage(countdownBody(secondsLeft));
                return;
            }
            UICueEvent.Send(Root, UICue.Back);
            Answer(onCancel);
        }

        void Answer(Action chosen)
        {
            countdown?.Pause();
            countdown = null;
            // taken before closing, so a callback that asks a new question can't have this one wipe it
            onConfirm = null;
            onAlternative = null;
            onCancel = null;
            // closed first, so the callback runs with the asking screen back on top, as if the dialog had never been there
            Close();
            chosen?.Invoke();
        }

        void SetMessage(string body)
        {
            message.text = body;
            message.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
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
            // no shortcut of its own: the face buttons are Cancel and Confirm, so this one is chosen by navigating to it
            var alternative = new MenuButton { name = "alternative" };
            alternative.style.display = DisplayStyle.None;
            var confirm = new MenuAction { name = "confirm", Action = "UI/Confirm" };
            actions.Add(cancel);
            actions.Add(alternative);
            actions.Add(confirm);
            dialog.Add(actions);
            root.Add(dialog);
            return root;
        }
    }
}
