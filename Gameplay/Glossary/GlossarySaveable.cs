using System;
using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // the glossary itself is static; this sits in the scene, next to JournalSaveable, because restoring needs the catalog
    [DisallowMultipleComponent]
    public class GlossarySaveable : SaveableBehaviour
    {
        [Serializable]
        class State
        {
            // entry asset names, in unlock order
            public List<string> unlocked = new();
            // the ones already looked at in the game menu; without this every entry would come back marked new after a load
            public List<string> seen = new();
        }

        // turns the saved entry names back into assets; without it the glossary saves but can't load
        [SerializeField] GlossaryCatalog catalog;

        public override string SaveKey => "glossary";

        protected override void Start()
        {
            // registering restores a loaded save on the spot, and Restore clears the glossary, so the starting entries go in after it
            base.Start();
            if (catalog == null) return;
            var startingEntries = new List<GlossaryEntry>();
            foreach (var entry in catalog.Entries)
            {
                if (entry != null && entry.UnlockedFromStart) startingEntries.Add(entry);
            }
            // the toasting overload, so a new game pops the welcome up; a loaded save already holds them, and nothing new means no toast
            Glossary.Unlock(startingEntries);
        }

        public override string Capture()
        {
            var state = new State();
            foreach (var entry in Glossary.Unlocked)
            {
                // saves fine either way, but an entry the catalog doesn't list can't be found again on load
                if (catalog == null || !catalog.Contains(entry)) Debug.LogWarning($"[GlossarySaveable] '{entry.name}' isn't in the glossary catalog and will be lost on load. Run Find All Glossary Entries In Project on the catalog.", this);
                state.unlocked.Add(entry.name);
                if (Glossary.IsSeen(entry)) state.seen.Add(entry.name);
            }
            return JsonUtility.ToJson(state);
        }

        public override void Restore(string json)
        {
            var state = JsonUtility.FromJson<State>(json);
            // Continue replaces whatever this session unlocked before quitting to the menu
            Glossary.Clear();
            if (catalog == null)
            {
                if (state.unlocked.Count > 0) Debug.LogWarning("[GlossarySaveable] No glossary catalog assigned; the saved glossary can't be loaded.", this);
                return;
            }
            foreach (string id in state.unlocked)
            {
                var entry = catalog.Find(id);
                if (entry != null) Glossary.Unlock(entry);
                else Debug.LogWarning($"[GlossarySaveable] Saved glossary entry '{id}' isn't in the catalog; it was renamed or removed.", this);
            }
            // a missing entry already warned above, so it's skipped here without a second warning
            foreach (string id in state.seen) Glossary.MarkSeen(catalog.Find(id));
        }
    }
}
