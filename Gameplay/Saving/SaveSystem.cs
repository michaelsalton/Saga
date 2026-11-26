using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Saga.Gameplay
{
    public static class SaveSystem
    {
        static readonly List<ISaveable> registered = new();
        // keys from a Continue not yet handed to their system; a system restores the moment it registers, so order doesn't matter
        static readonly HashSet<string> pendingRestore = new();
        // every section known this session: loaded, captured, or both; saving starts from here so sections nobody claimed survive
        static SaveGame session = new();
        // Time.time is scaled, so it stands still while paused or under the loading cover; the difference from here is pure play
        static float timeAtSessionStart;
        // the loaded instance the pending restore is for; matched by handle, because reloading the current scene briefly has two with one name
        static Scene restoreScene;

        public static float PlaySeconds => session.playSeconds + (Time.time - timeAtSessionStart);

        // with domain reload off, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            registered.Clear();
            pendingRestore.Clear();
            session = new SaveGame();
            timeAtSessionStart = 0f;
            restoreScene = default;
            // engine events outlive the domain too; removing first keeps each to one subscription per session
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        public static void BeginNew()
        {
            Detach();
            session = new SaveGame();
            timeAtSessionStart = Time.time;
        }

        public static void BeginFromSave(SaveGame save)
        {
            Detach();
            session = save;
            // the save's playSeconds is the baseline; time from here on adds to it
            timeAtSessionStart = Time.time;
            foreach (var section in save.sections) pendingRestore.Add(section.key);
        }

        // the run being left is thrown away; its saveables are forgotten now, so their Unregister on unload can't capture into the new session
        static void Detach()
        {
            registered.Clear();
            pendingRestore.Clear();
            restoreScene = default;
        }

        public static void Register(ISaveable saveable)
        {
            if (registered.Contains(saveable)) return;
            foreach (var other in registered)
            {
                // two systems on one key would overwrite each other's section on every save
                if (other.SaveKey == saveable.SaveKey) Debug.LogWarning($"[SaveSystem] Two saveables share the key '{saveable.SaveKey}'; one will overwrite the other.");
            }
            registered.Add(saveable);
            if (!pendingRestore.Remove(saveable.SaveKey) || !session.TryGet(saveable.SaveKey, out string json)) return;
            try
            {
                saveable.Restore(json);
            }
            catch (Exception exception)
            {
                // one system's bad section shouldn't stop the rest of the load
                Debug.LogWarning($"[SaveSystem] Restoring '{saveable.SaveKey}' failed: {exception.Message}");
            }
        }

        public static void Unregister(ISaveable saveable)
        {
            if (!registered.Remove(saveable)) return;
            // captured on the way out, so leaving a scene keeps its state in the session for the next save
            CaptureInto(session, saveable);
        }

        public static bool Save(string sceneName, string location, string slot)
        {
            foreach (var saveable in registered) CaptureInto(session, saveable);
            session.sceneName = sceneName;
            session.location = location;
            session.version = SaveGame.CurrentVersion;
            // folded in and the clock restarted, so the next save adds only the time since this one
            session.playSeconds = PlaySeconds;
            timeAtSessionStart = Time.time;
            session.savedAtTicks = DateTime.UtcNow.Ticks;
            return session.Write(slot);
        }

        static void CaptureInto(SaveGame save, ISaveable saveable)
        {
            try
            {
                save.Set(saveable.SaveKey, saveable.Capture());
            }
            catch (Exception exception)
            {
                // the section keeps its last good value rather than the whole save failing
                Debug.LogWarning($"[SaveSystem] Capturing '{saveable.SaveKey}' failed: {exception.Message}");
            }
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // the first instance of the save's scene to arrive after the load began is the one the restore is for
            if (pendingRestore.Count > 0 && !restoreScene.IsValid() && scene.name == session.sceneName) restoreScene = scene;
        }

        static void OnSceneUnloaded(Scene scene)
        {
            // once the restore's scene goes, anything unclaimed is stale; an older instance with the same name leaving doesn't count
            if (scene != restoreScene) return;
            pendingRestore.Clear();
            restoreScene = default;
        }
    }
}
