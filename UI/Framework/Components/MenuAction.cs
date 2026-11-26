using Unity.Properties;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // a menu button with its shortcut's glyph in front; pressing the shortcut clicks it, so screens only wire clicked
    [UxmlElement]
    public partial class MenuAction : MenuButton
    {
        public const string ActionUssClassName = "menu-action";
        public const string LabelUssClassName = ActionUssClassName + "__label";

        readonly ControlHint hint;
        readonly Label label;
        InputAction boundAction;

        [UxmlAttribute]
        public string Action
        {
            get => hint.Action;
            set => hint.Action = value;
        }

        // the button's own text would draw over the hint, so the words go in a child label instead
        [UxmlAttribute("label"), CreateProperty]
        public string LabelText
        {
            get => label.text;
            set => label.text = value;
        }

        // off for Cancel: ScreenStack already turns Cancel into Back, and a second handler would pop twice
        [UxmlAttribute]
        public bool InputTriggers { get; set; } = true;

        public MenuAction()
        {
            AddToClassList(ActionUssClassName);
            hint = new ControlHint();
            label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(LabelUssClassName);
            Add(hint);
            Add(label);
            RegisterCallback<AttachToPanelEvent>(_ => BindShortcut());
            RegisterCallback<DetachFromPanelEvent>(_ => UnbindShortcut());
        }

        void BindShortcut()
        {
            if (!InputTriggers || boundAction != null) return;
            boundAction = ActiveInput.Actions?.FindAction(Action);
            if (boundAction == null) return;
            boundAction.performed += OnShortcutPerformed;
            // the UI module enables only the actions it drives; left on afterwards because other screens' rows share it
            boundAction.Enable();
        }

        void UnbindShortcut()
        {
            if (boundAction == null) return;
            boundAction.performed -= OnShortcutPerformed;
            boundAction = null;
        }

        void OnShortcutPerformed(InputAction.CallbackContext _)
        {
            var screen = OwningScreen();
            // a covered screen stays attached under the one on top, so only the top screen's row answers
            if (screen == null || screen.Stack?.Top != screen || screen.IsCapturingInput) return;
            if (!enabledInHierarchy) return;
            // routed as Submit so it runs the same clicked handlers a mouse click or the South button would
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = this;
            SendEvent(submit);
        }

        UIScreen OwningScreen()
        {
            for (var element = parent; element != null; element = element.parent)
            {
                if (element.userData is UIScreen screen) return screen;
            }
            return null;
        }
    }
}
