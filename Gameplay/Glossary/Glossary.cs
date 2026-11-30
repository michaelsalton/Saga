using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // static for the same reason as Journal: a scene load destroys every object, and what the player has learned has to ride across
    public static class Glossary
    {
        // in unlock order, so the menu lists terms the way the player came across them
        static readonly List<GlossaryEntry> unlocked = new();
        // looked at in the game menu, so a loaded game doesn't mark everything new again
        static readonly HashSet<GlossaryEntry> seen = new();

        public static IReadOnlyList<GlossaryEntry> Unlocked => unlocked;

        // with domain reload off in Enter Play Mode settings, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        // false when it was already unlocked, so callers can tell a first discovery from a repeat
        public static bool Unlock(GlossaryEntry entry)
        {
            if (entry == null || unlocked.Contains(entry)) return false;
            unlocked.Add(entry);
            return true;
        }

        // Unlock plus the "New glossary entry" toast; what gameplay should call
        public static bool UnlockAndNotify(GlossaryEntry entry)
        {
            if (!Unlock(entry)) return false;
            Notifications.Post(new Notification(GameplayStrings.Get("notify.glossary_entry"), entry.Term, entry.Image));
            return true;
        }

        public static void UnlockAndNotify(IEnumerable<GlossaryEntry> entries)
        {
            if (entries == null) return;
            foreach (var entry in entries) UnlockAndNotify(entry);
        }

        public static bool Contains(GlossaryEntry entry) => entry != null && unlocked.Contains(entry);

        public static bool IsSeen(GlossaryEntry entry) => seen.Contains(entry);

        public static void MarkSeen(GlossaryEntry entry)
        {
            if (entry != null) seen.Add(entry);
        }

        public static void Clear()
        {
            unlocked.Clear();
            seen.Clear();
        }
    }
}
