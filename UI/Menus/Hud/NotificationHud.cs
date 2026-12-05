using System;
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
        [Tooltip("Most toasts on screen at once. A new one past this sends the oldest on its way out early.")]
        [Range(1, 10)]
        [SerializeField] int maxVisible = 4;

        // briefly on a toast that just absorbed a repeat, so the count going up is noticed
        const string BumpClass = "notification--bump";
        const long BumpMilliseconds = 120;

        class Toast
        {
            public VisualElement Element;
            public Label TitleLabel;
            // what the toast was posted with; a later post matching both is the same news again
            public string Title;
            public string Detail;
            public Texture2D Icon;
            public NotificationChannel Channel;
            public int Count = 1;
            public float Age;
            public bool Shown;
            // negative until the fade-out starts, then the USS transition's length
            public float FadeSeconds = -1f;
        }

        readonly List<Toast> toasts = new();
        // one stack per channel, each placed by its own notifications--<channel> class in Hud.uss
        readonly Dictionary<NotificationChannel, VisualElement> columns = new();
        bool hudVisibleLastFrame;

        void Awake()
        {
            foreach (NotificationChannel channel in Enum.GetValues(typeof(NotificationChannel)))
            {
                var column = new VisualElement { pickingMode = PickingMode.Ignore };
                column.AddToClassList("notifications");
                column.AddToClassList("notifications--" + channel.ToString().ToLowerInvariant());
                uiRoot.Hud.Add(column, withinSafeArea: true);
                columns[channel] = column;
            }
        }

        void OnDestroy()
        {
            foreach (var column in columns.Values) uiRoot.Hud.Remove(column);
        }

        void OnEnable() => Notifications.Posted += OnPosted;

        void OnDisable() => Notifications.Posted -= OnPosted;

        void OnPosted(Notification notification)
        {
            // picking up five herbs in a row is one toast counting up, not five stacked
            var repeat = toasts.Find(existing => existing.FadeSeconds < 0f && existing.Channel == notification.Channel && existing.Title == notification.Title
                && existing.Detail == notification.Detail && existing.Icon == notification.Icon);
            if (repeat != null)
            {
                Merge(repeat);
                return;
            }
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
            var titleLabel = MakeLabel(notification.Title, ToastClass + "__title");
            text.Add(titleLabel);
            if (!string.IsNullOrEmpty(notification.Detail)) text.Add(MakeLabel(notification.Detail, ToastClass + "__detail"));
            toast.Add(text);
            columns[notification.Channel].Add(toast);
            toasts.Add(new Toast
            {
                Element = toast,
                TitleLabel = titleLabel,
                Title = notification.Title,
                Detail = notification.Detail,
                Icon = notification.Icon,
                Channel = notification.Channel,
            });
            EnforceCap(notification.Channel);
        }

        void Merge(Toast toast)
        {
            toast.Count++;
            toast.TitleLabel.text = $"{toast.Title} ×{toast.Count}";
            // the clock starts over, so a run of pickups keeps the toast up until the run ends
            toast.Age = 0f;
            // one not yet shown sounds when it appears; one already up sounds again for the repeat
            if (!toast.Shown) return;
            UICueEvent.Send(toast.Element, UICue.Notify);
            toast.Element.AddToClassList(BumpClass);
            toast.Element.schedule.Execute(() => toast.Element.RemoveFromClassList(BumpClass)).StartingIn(BumpMilliseconds);
        }

        // per channel, since each column has its own room; oldest first in the list, and those already fading don't count
        void EnforceCap(NotificationChannel channel)
        {
            int staying = toasts.FindAll(toast => toast.Channel == channel && toast.FadeSeconds < 0f).Count;
            for (int i = 0; i < toasts.Count && staying > maxVisible; i++)
            {
                var toast = toasts[i];
                if (toast.Channel != channel || toast.FadeSeconds >= 0f) continue;
                staying--;
                // never seen, e.g. posted while a menu hid the HUD: dropped quietly rather than flashed up just to fade
                if (!toast.Shown)
                {
                    toast.Element.RemoveFromHierarchy();
                    toasts.RemoveAt(i--);
                    continue;
                }
                // aged out, so the next Advance starts its fade the same way time would have
                toast.Age = Mathf.Max(toast.Age, showSeconds);
            }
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
