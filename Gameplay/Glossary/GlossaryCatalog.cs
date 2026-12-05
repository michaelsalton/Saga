using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // a build only ships assets something references; a name in a save file can't pull an entry in, so this list does
    [CreateAssetMenu(menuName = "Saga/Glossary Catalog")]
    public class GlossaryCatalog : ScriptableObject
    {
        [SerializeField] List<GlossaryEntry> entries = new();

        // every entry in the game, so the glossary can hold a "???" slot for ones not unlocked yet
        public IReadOnlyList<GlossaryEntry> Entries => entries;

        // the asset's name is its save id, so renaming an entry asset orphans it in saves written before the rename
        public GlossaryEntry Find(string id)
        {
            foreach (var entry in entries)
            {
                if (entry != null && entry.name == id) return entry;
            }
            return null;
        }

        public bool Contains(GlossaryEntry entry) => entries.Contains(entry);

#if UNITY_EDITOR
        // a hand-kept list goes stale the first time an entry is added and the catalog forgotten
        // kept up to date by CatalogAutoRefresh whenever entries are added, removed, renamed or moved, and before every build; true when the list changed
        [ContextMenu("Find All Glossary Entries In Project")]
        void FindAllEntriesFromMenu() => FindAllEntries();

        public bool FindAllEntries()
        {
            var before = new List<GlossaryEntry>(entries);
            entries.Clear();
            var seenNames = new HashSet<string>();
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:GlossaryEntry"))
            {
                var entry = UnityEditor.AssetDatabase.LoadAssetAtPath<GlossaryEntry>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (entry == null) continue;
                // two entries sharing a name would load as whichever comes first in the list
                if (!seenNames.Add(entry.name)) Debug.LogWarning($"[GlossaryCatalog] Two glossary entries are named '{entry.name}'; rename one or saves can't tell them apart.", entry);
                entries.Add(entry);
            }
            if (before.Count == entries.Count && before.TrueForAll(entries.Contains)) return false;
            // a list changed from code isn't written to disk unless the asset is marked as changed
            UnityEditor.EditorUtility.SetDirty(this);
            return true;
        }
#endif
    }
}
