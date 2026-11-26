using System;
using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // the journal itself is static; this sits in the scene because restoring needs the catalog, and only a scene object can reference it
    [DisallowMultipleComponent]
    public class JournalSaveable : SaveableBehaviour
    {
        [Serializable]
        class State
        {
            // note asset names, in pickup order
            public List<string> collected = new();
            // the ones already looked at in the game menu; without this every note would come back marked new after a load
            public List<string> seen = new();
        }

        // turns the saved note names back into assets; without it the journal saves but can't load
        [SerializeField] NoteCatalog noteCatalog;

        public override string SaveKey => "journal";

        public override string Capture()
        {
            var state = new State();
            foreach (var note in Journal.Collected)
            {
                // saves fine either way, but a note the catalog doesn't list can't be found again on load
                if (noteCatalog == null || !noteCatalog.Contains(note)) Debug.LogWarning($"[JournalSaveable] '{note.name}' isn't in the note catalog and will be lost on load. Run Find All Notes In Project on the catalog.", this);
                state.collected.Add(note.name);
                if (Journal.IsSeen(note)) state.seen.Add(note.name);
            }
            return JsonUtility.ToJson(state);
        }

        public override void Restore(string json)
        {
            var state = JsonUtility.FromJson<State>(json);
            // Continue replaces whatever this session collected before quitting to the menu
            Journal.Clear();
            if (noteCatalog == null)
            {
                if (state.collected.Count > 0) Debug.LogWarning("[JournalSaveable] No note catalog assigned; the saved journal can't be loaded.", this);
                return;
            }
            foreach (string id in state.collected)
            {
                var note = noteCatalog.Find(id);
                if (note != null) Journal.Add(note);
                else Debug.LogWarning($"[JournalSaveable] Saved note '{id}' isn't in the catalog; it was renamed or removed.", this);
            }
            // a missing note already warned above, so it's skipped here without a second warning
            foreach (string id in state.seen) Journal.MarkSeen(noteCatalog.Find(id));
        }
    }
}
