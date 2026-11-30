using Saga.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Saga.Tools.Editor
{
    // fills the journal without walking to every note, for testing the game menu's lists, scrolling and toast stacking
    public static class JournalDebugMenu
    {
        const string MenuPath = "Saga/Debug/Collect All Notes";

        // every NoteAsset in the project, not just the catalog's, so a note missing from the catalog still shows up for testing
        [MenuItem(MenuPath)]
        static void CollectAllNotes()
        {
            int added = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:NoteAsset"))
            {
                var note = AssetDatabase.LoadAssetAtPath<NoteAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (!Journal.Add(note)) continue;
                // posted like a real pickup, so a big batch shows how the toast column stacks
                Notifications.Post(new Notification(GameplayStrings.Get("notify.item_collected"), note.Title, note.Image));
                added++;
            }
            Debug.Log($"[JournalDebugMenu] Collected {added} new notes.");
        }

        // the journal resets when Play starts, so collecting in Edit mode would be thrown away
        [MenuItem(MenuPath, validate = true)]
        static bool CanCollectAllNotes() => Application.isPlaying;

        const string GlossaryMenuPath = "Saga/Debug/Unlock All Glossary Entries";

        [MenuItem(GlossaryMenuPath)]
        static void UnlockAllGlossaryEntries()
        {
            int added = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:GlossaryEntry"))
            {
                var entry = AssetDatabase.LoadAssetAtPath<GlossaryEntry>(AssetDatabase.GUIDToAssetPath(guid));
                if (Glossary.UnlockAndNotify(entry)) added++;
            }
            Debug.Log($"[JournalDebugMenu] Unlocked {added} new glossary entries.");
        }

        [MenuItem(GlossaryMenuPath, validate = true)]
        static bool CanUnlockAllGlossaryEntries() => Application.isPlaying;
    }
}
