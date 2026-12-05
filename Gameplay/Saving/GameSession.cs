using System;

namespace Saga.Gameplay
{
    public static class GameSession
    {
        public static void NewGame(string sceneName)
        {
            // a second press during the fade would wipe the session the running load is carrying
            if (SceneLoader.IsLoading) return;
            SaveSystem.BeginNew();
            // the journal is static, so a run quit to the main menu would otherwise hand its notes to the next one
            Journal.Clear();
            Map.Clear();
            SceneLoader.Load(sceneName, waitForContinue: true);
        }

        // onCovered runs once the cover is opaque; loading from the pause menu closes the menu there
        public static void Continue(SaveGame save, Action onCovered = null)
        {
            // otherwise a Continue during a New Game load would apply this save to the new game's scene
            if (SceneLoader.IsLoading) return;
            // held by SaveSystem across the load; each system restores as it registers in the new scene
            SaveSystem.BeginFromSave(save);
            SceneLoader.Load(save.sceneName, onCovered, waitForContinue: true);
        }
    }
}
