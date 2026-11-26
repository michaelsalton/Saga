using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // static for the same reason as GameSession: a scene load destroys every object, and the journal has to ride across
    public static class Journal
    {
        // in pickup order, so the menu lists notes the way the player found them
        static readonly List<NoteAsset> collected = new();
        // looked at in the game menu; reading one in the pickup viewer doesn't count, so the menu can show where it went
        static readonly HashSet<NoteAsset> seen = new();

        public static IReadOnlyList<NoteAsset> Collected => collected;

        // with domain reload off in Enter Play Mode settings, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        // false when the note was already collected, so callers can tell a first pickup from a re-read
        public static bool Add(NoteAsset note)
        {
            // re-reading a note on the desk shouldn't list it twice
            if (note == null || collected.Contains(note)) return false;
            collected.Add(note);
            return true;
        }

        // a list walk; fine at a few dozen notes, worth a HashSet if it ever reaches hundreds
        public static bool Contains(NoteAsset note) => note != null && collected.Contains(note);

        public static bool IsSeen(NoteAsset note) => seen.Contains(note);

        public static void MarkSeen(NoteAsset note)
        {
            if (note != null) seen.Add(note);
        }

        public static void Clear()
        {
            collected.Clear();
            seen.Clear();
        }
    }
}
