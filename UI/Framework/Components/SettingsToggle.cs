using Unity.Localization;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // an on/off setting drawn like a SettingsStepper with two choices, "< OFF >" or "< ON >" over two dashes, so every row in a menu reads the same way.
    // Left picks Off and right picks On; Submit or a click on the row flips it
    [UxmlElement]
    public partial class SettingsToggle : SettingsField<bool>
    {
        public const string UssClassName = "settings-toggle";
        public const string CheckedUssClassName = UssClassName + "--checked";

        readonly Label valueLabel;
        readonly Label offArrow;
        readonly Label onArrow;
        readonly VisualElement offTick;
        readonly VisualElement onTick;

        public SettingsToggle() : this(null) { }

        public SettingsToggle(string label) : base(label)
        {
            AddToClassList(UssClassName);
            // the stepper's own classes, so a toggle and a stepper look the same without separate styles
            offArrow = CreateArrow("<", false);
            valueLabel = new Label { pickingMode = PickingMode.Ignore };
            valueLabel.AddToClassList(SettingsDropdown.ValueUssClassName);
            var ticks = new VisualElement { pickingMode = PickingMode.Ignore };
            ticks.AddToClassList(SettingsStepper.TicksUssClassName);
            offTick = CreateTick(ticks);
            onTick = CreateTick(ticks);
            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            middle.AddToClassList(SettingsStepper.MiddleUssClassName);
            middle.Add(valueLabel);
            middle.Add(ticks);
            onArrow = CreateArrow(">", true);
            Input.Add(offArrow);
            Input.Add(middle);
            Input.Add(onArrow);

            RegisterCallback<ClickEvent>(OnClick);
            RegisterCallback<NavigationSubmitEvent>(OnSubmit);
            RegisterCallback<NavigationMoveEvent>(OnNavigationMove);
            // the words follow a language change; subscribed only while shown, so a closed menu isn't kept alive by the static event
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged);
            Refresh();
        }

        public override void SetValueWithoutNotify(bool newValue)
        {
            base.SetValueWithoutNotify(newValue);
            Refresh();
        }

        void OnLocaleChanged(Locale _) => Refresh();

        void Refresh()
        {
            // the constructor's base call sets the value before these exist
            if (valueLabel == null) return;
            EnableInClassList(CheckedUssClassName, value);
            valueLabel.text = value ? Word("common.on", "On") : Word("common.off", "Off");
            offArrow.EnableInClassList(SettingsStepper.ArrowDisabledUssClassName, !value);
            onArrow.EnableInClassList(SettingsStepper.ArrowDisabledUssClassName, value);
            offTick.EnableInClassList(SettingsStepper.CurrentTickUssClassName, !value);
            onTick.EnableInClassList(SettingsStepper.CurrentTickUssClassName, value);
        }

        // English until Saga > Localization > Add Missing SagaUI Strings has added the entries
        static string Word(string key, string fallback) => UIStrings.TryGet(key, out var text) ? text : fallback;

        void OnClick(ClickEvent clickEvent)
        {
            value = !value;
            clickEvent.StopPropagation();
        }

        void OnSubmit(NavigationSubmitEvent submitEvent)
        {
            value = !value;
            submitEvent.StopPropagation();
        }

        // left is Off and right is On, like a two-choice stepper: pushing past the end gets the refusal sound instead of flipping back
        void OnNavigationMove(NavigationMoveEvent moveEvent)
        {
            int direction = HorizontalDirection(moveEvent);
            if (direction == 0) return;
            StepTo(direction > 0);
            ConsumeNavigation(moveEvent);
        }

        Label CreateArrow(string glyph, bool target)
        {
            var arrow = new Label(glyph);
            arrow.AddToClassList(SettingsDropdown.ArrowUssClassName);
            arrow.RegisterCallback<ClickEvent>(clickEvent =>
            {
                StepTo(target);
                // the row's own click would flip it straight back
                clickEvent.StopPropagation();
            });
            return arrow;
        }

        static VisualElement CreateTick(VisualElement ticks)
        {
            var tick = new VisualElement { pickingMode = PickingMode.Ignore };
            tick.AddToClassList(SettingsStepper.TickUssClassName);
            ticks.Add(tick);
            return tick;
        }
    }
}
