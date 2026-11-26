using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Saga.Rendering.Editor
{
    // Saga menu entries that swap into the furnace scene and back; they show in the Saga toolbar dropdown because it lists the Saga/ menu
    public static class SagaFurnaceMenu
    {
        // SessionState survives domain reloads but not an editor restart, which is how long "where was I" should last
        const string ReturnSceneKey = "Saga.Furnace.ReturnScene";
        const int MenuPriority = 200;

        static bool InFurnaceScene => SceneManager.GetActiveScene().path == SagaFurnaceBuilder.ScenePath;

        // OpenScene throws in play mode
        static bool CanSwitchScenes => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem("Saga/Enable Furnace Testing", false, MenuPriority)]
        static void EnableFurnaceTesting()
        {
            // false when the save prompt is cancelled, which should leave you where you are
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RememberReturnScene();

            if (!SagaFurnaceBuilder.SceneExists)
            {
                SagaFurnaceBuilder.BuildScene();
            }
            else
            {
                // re-run on every entry so features someone re-enabled on the furnace renderer get switched back off
                if (SagaFurnaceBuilder.EnsurePipeline() == null) return;
                EditorSceneManager.OpenScene(SagaFurnaceBuilder.ScenePath, OpenSceneMode.Single);
            }

            SagaFurnacePipelineSwap.Sync();
        }

        [MenuItem("Saga/Enable Furnace Testing", true)]
        static bool CanEnableFurnaceTesting() => CanSwitchScenes && !InFurnaceScene;

        [MenuItem("Saga/Disable Furnace Testing", false, MenuPriority + 1)]
        static void DisableFurnaceTesting()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string returnPath = SessionState.GetString(ReturnSceneKey, string.Empty);
            if (string.IsNullOrEmpty(returnPath) || AssetDatabase.LoadAssetAtPath<SceneAsset>(returnPath) == null)
            {
                Debug.LogWarning("[SagaFurnace] No scene to return to; opening an empty one");
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                return;
            }

            EditorSceneManager.OpenScene(returnPath, OpenSceneMode.Single);
        }

        [MenuItem("Saga/Disable Furnace Testing", true)]
        static bool CanDisableFurnaceTesting() => CanSwitchScenes && InFurnaceScene;

        [MenuItem("Saga/Rebuild Furnace Scene", false, MenuPriority + 2)]
        static void RebuildFurnaceScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RememberReturnScene();
            SagaFurnaceBuilder.BuildScene();
            SagaFurnacePipelineSwap.Sync();
        }

        [MenuItem("Saga/Rebuild Furnace Scene", true)]
        static bool CanRebuildFurnaceScene() => CanSwitchScenes;

        // the furnace scene itself is never the place to return to, so a rebuild from inside it keeps the original scene
        static void RememberReturnScene()
        {
            string activePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(activePath) || activePath == SagaFurnaceBuilder.ScenePath) return;
            SessionState.SetString(ReturnSceneKey, activePath);
        }
    }
}
