using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // static for the same reason as Journal: a scene load destroys every object, and the places the player has found have to ride across
    public static class Map
    {
        // MapMarker ids rather than the markers themselves, because a marker's scene may not be loaded
        static readonly HashSet<string> discovered = new();

        public static IEnumerable<string> Discovered => discovered;

        // with domain reload off in Enter Play Mode settings, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        public static bool IsDiscovered(string id) => !string.IsNullOrEmpty(id) && discovered.Contains(id);

        // false when it was already discovered, so callers can tell a first find from a revisit
        public static bool Discover(string id) => !string.IsNullOrEmpty(id) && discovered.Add(id);

        // Discover plus the "Map updated" toast; what gameplay should call
        public static bool DiscoverAndNotify(string id, string label, Texture2D icon = null)
        {
            if (!Discover(id)) return false;
            Notifications.Post(new Notification(GameplayStrings.Get("notify.map_location"), label, icon));
            return true;
        }

        public static void Clear() => discovered.Clear();
    }
}
