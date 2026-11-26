using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Saga.Gameplay
{
    [Serializable]
    public class SaveSection
    {
        public string key;
        // the owning system's own JSON; JsonUtility can't hold an untyped object, so it rides as a string
        public string json;
    }

    [Serializable]
    public class SaveGame
    {
        // bump when the layout changes; a file with another version is refused instead of misread
        public const int CurrentVersion = 2;

        public int version = CurrentVersion;
        // where Continue loads; each system's state lives in its section, not up here
        public string sceneName;
        // what the slot list shows; a scene's file name is for the build, not the player
        public string location;
        // UTC ticks; JsonUtility can't write a DateTime, and a long sorts and round-trips exactly
        public long savedAtTicks;
        // seconds of unpaused play across every session that led to this save
        public float playSeconds;
        public List<SaveSection> sections = new();

        public DateTime SavedAt => new(savedAtTicks, DateTimeKind.Utc);

        public bool TryGet(string key, out string json)
        {
            foreach (var section in sections)
            {
                if (section.key != key) continue;
                json = section.json;
                return true;
            }
            json = null;
            return false;
        }

        public void Set(string key, string json)
        {
            foreach (var section in sections)
            {
                if (section.key != key) continue;
                section.json = json;
                return;
            }
            sections.Add(new SaveSection { key = key, json = json });
        }

        // null when there's no save, or it can't be read, or it's another version, or its scene no longer exists
        public static SaveGame Load(string slot)
        {
            string path = SaveSlots.FilePath(slot);
            if (!File.Exists(path)) return null;
            try
            {
                var save = JsonUtility.FromJson<SaveGame>(File.ReadAllText(path));
                if (save == null) return null;
                if (save.version != CurrentVersion)
                {
                    Debug.LogWarning($"[SaveGame] {path} is version {save.version}, expected {CurrentVersion}; ignoring it.");
                    return null;
                }
                // a renamed or removed scene would make Continue a button that does nothing
                if (!Application.CanStreamedLevelBeLoaded(save.sceneName)) return null;
                return save;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[SaveGame] Couldn't read {path}: {exception.Message}");
                return null;
            }
        }

        public bool Write(string slot)
        {
            string path = SaveSlots.FilePath(slot);
            try
            {
                AtomicFile.Write(path, JsonUtility.ToJson(this, prettyPrint: true));
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[SaveGame] Couldn't write {path}: {exception.Message}");
                return false;
            }
        }
    }
}
