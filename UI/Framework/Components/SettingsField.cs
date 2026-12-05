using System;
using System.Collections.Generic;
using Unity.Properties;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public abstract class SettingsField<TValue> : BaseField<TValue>, IDescribedItem
    {
        public const string RowUssClassName = "settings-row";

        protected VisualElement Input { get; }

        string description;

        // shown in the info panel beside the menu while this row has focus; CreateProperty lets a LocalizedString in UXML write it
        [CreateProperty]
        public string Description
        {
            get => description;
            set
            {
                if (description == value) return;
                description = value;
                NotifyDescriptionChanged();
            }
        }

        public string InfoTitle => label;
        public virtual IReadOnlyList<string> OptionNames => null;
        public virtual IReadOnlyList<string> OptionDescriptions => null;
        public virtual int SelectedOption => -1;
        public event Action DescriptionChanged;

        protected SettingsField(string label) : base(label, null)
        {
            AddToClassList(RowUssClassName);
            AddToClassList(UIScreen.MenuItemClass);
            // the row itself holds focus, so :focus styles the whole row and navigation events land here
            focusable = true;
            delegatesFocus = false;
            Input = this.Q(className: inputUssClassName);
            // only a real assignment raises ChangeEvent, so values pushed in by binding or Reset stay silent
            RegisterCallback<ChangeEvent<TValue>>(OnValueChanged);
        }

        // the cue's position in a range, for a sound that follows the value; negative for rows whose values have no order
        protected virtual float CuePosition => -1f;

        // a step that lands on the current value hit the end of the range, so it gets the refusal sound instead
        protected void StepTo(TValue newValue)
        {
            if (EqualityComparer<TValue>.Default.Equals(newValue, value)) UICueEvent.Send(this, UICue.Denied);
            else value = newValue;
        }

        protected void NotifyDescriptionChanged() => DescriptionChanged?.Invoke();

        // a held direction arrives as presses this close together (the UI module's repeat rate); anything slower is the player tapping
        const float HeldRepeatGap = 0.2f;
        // repeats before each doubling of the step: a short hold stays precise, a long one crosses the range quickly
        const int RepeatsPerSpeedUp = 5;
        // doublings at most: 4x the tap step
        const int MaxSpeedUps = 2;

        float lastStepTime = float.NegativeInfinity;
        int lastStepDirection;
        int heldRepeats;

        // how many steps one press should move: 1 for taps, then 2, then 4 the longer the same direction is held
        protected int HeldStepMultiplier(int direction)
        {
            // unscaled: the pause menu sets the time scale to 0
            float now = UnityEngine.Time.unscaledTime;
            bool held = direction == lastStepDirection && now - lastStepTime < HeldRepeatGap;
            heldRepeats = held ? heldRepeats + 1 : 0;
            lastStepTime = now;
            lastStepDirection = direction;
            // the shift is capped before it is taken: C# wraps shift counts past 31, so an uncapped long hold would drop back to 1
            return 1 << UnityEngine.Mathf.Min(heldRepeats / RepeatsPerSpeedUp, MaxSpeedUps);
        }

        protected static int HorizontalDirection(NavigationMoveEvent moveEvent) => moveEvent.direction switch
        {
            NavigationMoveEvent.Direction.Left => -1,
            NavigationMoveEvent.Direction.Right => 1,
            _ => 0,
        };

        // left/right was used to change the value, so focus must not also move to a neighbour
        protected void ConsumeNavigation(NavigationMoveEvent moveEvent)
        {
            focusController?.IgnoreEvent(moveEvent);
            moveEvent.StopPropagation();
        }

        void OnValueChanged(ChangeEvent<TValue> changeEvent)
        {
            // a field also hears same-typed changes bubbling from its children, e.g. a float field's inner Slider
            if (changeEvent.target != this) return;
            UICueEvent.Send(this, UICue.ValueStep, CuePosition);
        }
    }
}
