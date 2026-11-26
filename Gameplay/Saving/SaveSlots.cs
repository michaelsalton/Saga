using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Saga.Gameplay
{
    public static class SaveSlots
    {
        // written by the game at safe moments, never chosen by the player
        public const string Autosave = "autosave";
        public const int ManualCount = 3;

        public static string Manual(int index) => $"slot{index + 1}";

        public static IEnumerable<string> All
        {
            get
            {
                yield return Autosave;
                for (int i = 0; i < ManualCount; i++) yield return Manual(i);
            }
        }

        public static string FilePath(string slot) => Path.Combine(Application.persistentDataPath, $"save_{slot}.json");

        public static string ThumbnailPath(string slot) => Path.Combine(Application.persistentDataPath, $"save_{slot}.png");

        public static string DisplayName(string slot)
        {
            if (slot == Autosave) return GameplayStrings.Get("saves.autosave");
            for (int i = 0; i < ManualCount; i++)
            {
                if (slot == Manual(i)) return GameplayStrings.Get("saves.slot", i + 1);
            }
            return slot;
        }

        // what Continue loads: the newest save across every slot, autosave included
        public static SaveGame MostRecent()
        {
            SaveGame newest = null;
            foreach (string slot in All)
            {
                var save = SaveGame.Load(slot);
                if (save != null && (newest == null || save.savedAtTicks > newest.savedAtTicks)) newest = save;
            }
            return newest;
        }
    }
}
