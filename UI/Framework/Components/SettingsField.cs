using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public abstract class SettingsField<TValue> : BaseField<TValue>
    {
        public const string RowUssClassName = "settings-row";

        protected VisualElement Input { get; }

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

        // a step that lands on the current value hit the end of the range, so it gets the refusal sound instead
        protected void StepTo(TValue newValue)
        {
            if (EqualityComparer<TValue>.Default.Equals(newValue, value)) UICueEvent.Send(this, UICue.Denied);
            else value = newValue;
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
            UICueEvent.Send(this, UICue.ValueStep);
        }
    }
}
