using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // a build only ships assets something references; a name in a save file can't pull a note in, so this list does
    [CreateAssetMenu(menuName = "Saga/Note Catalog")]
    public class NoteCatalog : ScriptableObject
    {
        [SerializeField] List<NoteAsset> notes = new();

        // every note in the game, so the journal can hold a "???" slot for ones not picked up yet
        public IReadOnlyList<NoteAsset> Notes => notes;

        // the asset's name is its save id, so renaming a note asset orphans it in saves written before the rename
        public NoteAsset Find(string id)
        {
            foreach (var note in notes)
            {
                if (note != null && note.name == id) return note;
            }
            return null;
        }

        public bool Contains(NoteAsset note) => notes.Contains(note);

#if UNITY_EDITOR
        // a hand-kept list goes stale the first time a note is added and the catalog forgotten
        // kept up to date by CatalogAutoRefresh whenever notes are added, removed, renamed or moved, and before every build; true when the list changed
        [ContextMenu("Find All Notes In Project")]
        void FindAllNotesFromMenu() => FindAllNotes();

        public bool FindAllNotes()
        {
            var before = new List<NoteAsset>(notes);
            notes.Clear();
            var seenNames = new HashSet<string>();
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:NoteAsset"))
            {
                var note = UnityEditor.AssetDatabase.LoadAssetAtPath<NoteAsset>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (note == null) continue;
                // two notes sharing a name would load as whichever comes first in the list
                if (!seenNames.Add(note.name)) Debug.LogWarning($"[NoteCatalog] Two notes are named '{note.name}'; rename one or saves can't tell them apart.", note);
                notes.Add(note);
            }
            if (before.Count == notes.Count && before.TrueForAll(notes.Contains)) return false;
            // a list changed from code isn't written to disk unless the asset is marked as changed
            UnityEditor.EditorUtility.SetDirty(this);
            return true;
        }
#endif
    }
}
