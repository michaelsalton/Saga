using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class NotificationHud : MonoBehaviour
    {
        const string ToastClass = "notification";
        // a class toggle instead of display, so the USS opacity transition can fade it
        const string VisibleClass = "notification--visible";

        [SerializeField] UIRoot uiRoot;
        [Range(0.5f, 10f)]
        [SerializeField] float showSeconds = 2.5f;

        class Toast
        {
            public VisualElement Element;
            public float Age;
            public bool Shown;
            // negative until the fade-out starts, then the USS transition's length
            public float FadeSeconds = -1f;
        }

        readonly List<Toast> toasts = new();
        VisualElement column;
        bool hudVisibleLastFrame;

        void Awake()
        {
            column = new VisualElement { pickingMode = PickingMode.Ignore };
            column.AddToClassList("notifications");
            uiRoot.Hud.Add(column);
        }

        void OnDestroy() => uiRoot.Hud.Remove(column);

        void OnEnable() => Notifications.Posted += OnPosted;

        void OnDisable() => Notifications.Posted -= OnPosted;

        void OnPosted(Notification notification)
        {
            var toast = new VisualElement { pickingMode = PickingMode.Ignore };
            toast.AddToClassList(ToastClass);
            if (notification.Icon != null)
            {
                // cropped to fill the square, so every toast's icon is the same size whatever the photo's shape
                var icon = new Image { image = notification.Icon, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                icon.AddToClassList(ToastClass + "__icon");
                toast.Add(icon);
            }
            var text = new VisualElement { pickingMode = PickingMode.Ignore };
            text.AddToClassList(ToastClass + "__text");
            text.Add(MakeLabel(notification.Title, ToastClass + "__title"));
            if (!string.IsNullOrEmpty(notification.Detail)) text.Add(MakeLabel(notification.Detail, ToastClass + "__detail"));
            toast.Add(text);
            column.Add(toast);
            toasts.Add(new Toast { Element = toast });
        }

        static Label MakeLabel(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }

        void Update()
        {
            bool hudVisible = !uiRoot.Hud.Hidden;
            // waits a frame after the HUD reappears, so the toast's opacity 0 has been resolved and there's something to fade from
            if (hudVisible && hudVisibleLastFrame) Advance(Time.unscaledDeltaTime);
            hudVisibleLastFrame = hudVisible;
        }

        void Advance(float deltaTime)
        {
            // backwards, so removing a finished toast doesn't skip the one after it
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                var toast = toasts[i];
                if (!toast.Shown)
                {
                    toast.Element.AddToClassList(VisibleClass);
                    toast.Shown = true;
                    // on appearing, not on posting: a toast posted behind the note viewer should sound when the player sees it
                    UICueEvent.Send(toast.Element, UICue.Notify);
                    continue;
                }
                toast.Age += deltaTime;
                if (toast.Age < showSeconds) continue;
                if (toast.FadeSeconds < 0f)
                {
                    toast.Element.RemoveFromClassList(VisibleClass);
                    // read from the resolved style so Hud.uss is the only place the fade's length is set
                    toast.FadeSeconds = LongestTransition(toast.Element);
                }
                if (toast.Age < showSeconds + toast.FadeSeconds) continue;
                toast.Element.RemoveFromHierarchy();
                toasts.RemoveAt(i);
            }
        }

        // a timer instead of TransitionEndEvent: the event never comes if the HUD is hidden or the transition is interrupted mid-fade
        static float LongestTransition(VisualElement element)
        {
            float longest = 0f;
            foreach (var duration in element.resolvedStyle.transitionDuration)
            {
                float seconds = duration.unit == TimeUnit.Millisecond ? duration.value / 1000f : duration.value;
                longest = Mathf.Max(longest, seconds);
            }
            return longest;
        }
    }
}
