using System;
using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // the map's discoveries are static; this sits in the scene so the save system has something to register, the same as JournalSaveable
    [DisallowMultipleComponent]
    public class MapSaveable : SaveableBehaviour
    {
        [Serializable]
        class State
        {
            // MapMarker ids
            public List<string> discovered = new();
        }

        public override string SaveKey => "map";

        public override string Capture()
        {
            var state = new State();
            state.discovered.AddRange(Map.Discovered);
            return JsonUtility.ToJson(state);
        }

        public override void Restore(string json)
        {
            var state = JsonUtility.FromJson<State>(json);
            // Continue replaces whatever this session found before quitting to the menu
            Map.Clear();
            foreach (string id in state.discovered) Map.Discover(id);
        }
    }
}
