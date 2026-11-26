using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // one rebindable binding: the label names it, the value shows what it's bound to
    [UxmlElement]
    public partial class KeyBindingRow : SettingsField<string>
    {
        public const string UssClassName = "settings-binding";
        public const string ValueUssClassName = UssClassName + "__value";
        public const string ListeningUssClassName = UssClassName + "--listening";

        readonly Label valueLabel;
        bool listening;
        int listeningEndFrame = -1;

        // raised on click or Submit; the page starts the rebind, the row only shows it
        public event Action<KeyBindingRow> Activated;

        public InputAction BoundAction { get; set; }
        public int BindingIndex { get; set; }
        // set by the page, which knows its device; the device in use may be the other one
        public string ListeningText { get; set; } = "Press a key";

        public bool Listening
        {
            get => listening;
            set
            {
                if (listening && !value) listeningEndFrame = Time.frameCount;
                listening = value;
                EnableInClassList(ListeningUssClassName, value);
                RefreshValueLabel();
            }
        }

        // the press that ends a rebind can still reach the UI a frame later as Submit, Cancel or a move
        public bool IsCapturing => listening || Time.frameCount <= listeningEndFrame + 1;

        public KeyBindingRow() : this(null) { }

        public KeyBindingRow(string label) : base(label)
        {
            AddToClassList(UssClassName);
            valueLabel = new Label();
            valueLabel.AddToClassList(ValueUssClassName);
            Input.Add(valueLabel);

            RegisterCallback<ClickEvent>(OnClick);
            RegisterCallback<NavigationSubmitEvent>(OnSubmit);
            RegisterCallback<NavigationMoveEvent>(OnNavigationMove);
        }

        public override void SetValueWithoutNotify(string newValue)
        {
            base.SetValueWithoutNotify(newValue);
            RefreshValueLabel();
        }

        void OnClick(ClickEvent clickEvent)
        {
            if (!IsCapturing) Activated?.Invoke(this);
            clickEvent.StopPropagation();
        }

        void OnSubmit(NavigationSubmitEvent submitEvent)
        {
            if (!IsCapturing) Activated?.Invoke(this);
            submitEvent.StopPropagation();
        }

        void OnNavigationMove(NavigationMoveEvent moveEvent)
        {
            // an arrow key pressed to bind it mustn't also move focus off the row
            if (IsCapturing) ConsumeNavigation(moveEvent);
        }

        void RefreshValueLabel()
        {
            if (listening) valueLabel.text = ListeningText;
            else valueLabel.text = string.IsNullOrEmpty(value) ? "-" : value;
        }
    }
}
