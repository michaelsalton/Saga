using System.Collections.Generic;
using System.Linq;
using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [UxmlElement]
    public partial class SettingsStepper : SettingsField<int>
    {
        public const string UssClassName = "settings-stepper";
        public const string ArrowDisabledUssClassName = SettingsDropdown.ArrowUssClassName + "--disabled";
        // between the arrows: the value over a row of dashes, one per choice, the current one lit, so the player can see where in the list they are
        public const string MiddleUssClassName = UssClassName + "__middle";
        public const string TicksUssClassName = UssClassName + "__ticks";
        public const string TickUssClassName = UssClassName + "__tick";
        public const string CurrentTickUssClassName = TickUssClassName + "--current";

        readonly Label valueLabel;
        readonly VisualElement ticks;
        readonly Label previousArrow;
        readonly Label nextArrow;
        List<string> choices = new();
        List<string> choiceDescriptions = new();

        // set from code or a ToTarget binding; UXML attributes can't hold lists
        [CreateProperty]
        public List<string> Choices
        {
            get => choices;
            set
            {
                choices = value ?? new List<string>();
                Refresh();
            }
        }

        // one line per choice, in the same order, for the info panel
        [CreateProperty]
        public List<string> ChoiceDescriptions
        {
            get => choiceDescriptions;
            set
            {
                choiceDescriptions = value ?? new List<string>();
                NotifyDescriptionChanged();
            }
        }

        public override IReadOnlyList<string> OptionNames => choices;
        public override IReadOnlyList<string> OptionDescriptions => choiceDescriptions;
        public override int SelectedOption => value;

        // fixed lists go straight into UXML as "Low,Medium,High"; lists built at runtime come through Choices.
        // CreateProperty so a LocalizedString can bind a translated "Low,Medium,High" entry here: UXML can't bind a list from a table directly
        [UxmlAttribute, CreateProperty]
        public string Options
        {
            get => string.Join(",", choices);
            set => Choices = string.IsNullOrEmpty(value) ? new List<string>() : value.Split(',').Select(option => option.Trim()).ToList();
        }

        // ChoiceDescriptions as one string for a LocalizedString to bind, split on "|" because the descriptions themselves have commas
        [UxmlAttribute, CreateProperty]
        public string ChoiceDescriptionText
        {
            get => string.Join("|", choiceDescriptions);
            set => ChoiceDescriptions = string.IsNullOrEmpty(value) ? new List<string>() : value.Split('|').Select(line => line.Trim()).ToList();
        }

        public SettingsStepper() : this(null) { }

        public SettingsStepper(string label) : base(label)
        {
            AddToClassList(UssClassName);
            previousArrow = CreateArrow("<", -1);
            valueLabel = new Label();
            valueLabel.AddToClassList(SettingsDropdown.ValueUssClassName);
            ticks = new VisualElement { pickingMode = PickingMode.Ignore };
            ticks.AddToClassList(TicksUssClassName);
            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            middle.AddToClassList(MiddleUssClassName);
            middle.Add(valueLabel);
            middle.Add(ticks);
            nextArrow = CreateArrow(">", 1);
            Input.Add(previousArrow);
            Input.Add(middle);
            Input.Add(nextArrow);

            RegisterCallback<NavigationMoveEvent>(OnNavigationMove);
        }

        public override void SetValueWithoutNotify(int newValue)
        {
            base.SetValueWithoutNotify(newValue);
            Refresh();
        }

        void Step(int direction)
        {
            if (choices.Count == 0) return;
            // clamped, not wrapped: Ultra plus one stays Ultra
            StepTo(Mathf.Clamp(value + direction, 0, choices.Count - 1));
        }

        void OnNavigationMove(NavigationMoveEvent moveEvent)
        {
            int direction = HorizontalDirection(moveEvent);
            if (direction == 0) return;
            Step(direction);
            ConsumeNavigation(moveEvent);
        }

        void Refresh()
        {
            bool hasChoice = value >= 0 && value < choices.Count;
            valueLabel.text = hasChoice ? choices[value] : "-";
            previousArrow.EnableInClassList(ArrowDisabledUssClassName, value <= 0);
            nextArrow.EnableInClassList(ArrowDisabledUssClassName, value >= choices.Count - 1);
            RefreshTicks();
            // the info panel highlights the selected option, so it follows every step and every reset
            NotifyDescriptionChanged();
        }

        // kept and reused, so stepping only moves the lit dash; rebuilt only when the number of choices changes
        void RefreshTicks()
        {
            if (ticks == null) return;
            while (ticks.childCount < choices.Count)
            {
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.AddToClassList(TickUssClassName);
                ticks.Add(tick);
            }
            while (ticks.childCount > choices.Count) ticks.RemoveAt(ticks.childCount - 1);
            for (int i = 0; i < ticks.childCount; i++) ticks[i].EnableInClassList(CurrentTickUssClassName, i == value);
        }

        Label CreateArrow(string glyph, int direction)
        {
            var arrow = new Label(glyph);
            arrow.AddToClassList(SettingsDropdown.ArrowUssClassName);
            arrow.RegisterCallback<ClickEvent>(clickEvent =>
            {
                Step(direction);
                clickEvent.StopPropagation();
            });
            return arrow;
        }
    }
}
