using System;
using UnityEngine;

namespace Saga.Gameplay
{
    // which stack of toasts a notification joins; each one is its own column on the HUD, placed in Hud.uss
    public enum NotificationChannel
    {
        General,
        Glossary,
    }

    public readonly struct Notification
    {
        // what happened, e.g. "Item collected"
        public readonly string Title;
        // which thing it happened to; null for a toast that's only a title
        public readonly string Detail;
        public readonly Texture2D Icon;
        public readonly NotificationChannel Channel;

        public Notification(string title, string detail = null, Texture2D icon = null, NotificationChannel channel = NotificationChannel.General)
        {
            Title = title;
            Detail = detail;
            Icon = icon;
            Channel = channel;
        }
    }

    // Gameplay can't see Saga.UI, so anything that wants a popup posts here and the HUD listens
    public static class Notifications
    {
        public static event Action<Notification> Posted;

        // with domain reload off, last session's destroyed HUD would still be subscribed
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Posted = null;

        public static void Post(Notification notification) => Posted?.Invoke(notification);

        public static void Post(string title) => Post(new Notification(title));
    }
}
