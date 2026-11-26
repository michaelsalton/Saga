using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Saga.Rendering.Editor
{
    // keeps one rule true: the furnace pipeline is active exactly while the furnace scene is the active scene
    [InitializeOnLoad]
    public class SagaFurnacePipelineSwap : IPreprocessBuildWithReport
    {
        // EditorPrefs rather than SessionState: quitting mid-test must still know what to restore on the next launch
        const string SavedPipelineKey = "Saga.Furnace.SavedPipelineGuid";
        // stands in for "this quality level had no override", which is a valid thing to restore
        const string NoOverride = "none";

        public int callbackOrder => 0;

        static SagaFurnacePipelineSwap()
        {
            // covers the Saga menu, the scene switcher and double-clicking a scene asset alike
            EditorSceneManager.activeSceneChangedInEditMode += (_, _) => Sync();
            EditorApplication.quitting += Restore;
            // deferred: pipeline assets aren't safe to swap while the domain is still reloading
            EditorApplication.delayCall += Sync;
        }

        // a build taken with the furnace scene open would otherwise ship the furnace pipeline
        public void OnPreprocessBuild(BuildReport report) => Restore();

        // also called by the menu after saving a freshly built scene, since saving to a new path doesn't raise a scene change
        public static void Sync()
        {
            if (SceneManager.GetActiveScene().path == SagaFurnaceBuilder.ScenePath) SwapToFurnace();
            else Restore();
        }

        // the quality level's override wins over the Graphics default, so that's the slot that has to change
        static void SwapToFurnace()
        {
            RenderPipelineAsset furnacePipeline = SagaFurnaceBuilder.LoadPipeline();
            if (furnacePipeline == null || QualitySettings.renderPipeline == furnacePipeline) return;

            // a second swap without a restore in between would overwrite the real original with the furnace asset
            if (!EditorPrefs.HasKey(SavedPipelineKey))
            {
                RenderPipelineAsset original = QualitySettings.renderPipeline;
                string originalGuid = original != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(original)) : NoOverride;
                EditorPrefs.SetString(SavedPipelineKey, originalGuid);
            }

            QualitySettings.renderPipeline = furnacePipeline;
            SceneView.RepaintAll();
        }

        // keyed on the saved value existing, so a project that never entered furnace mode is never touched
        static void Restore()
        {
            if (!EditorPrefs.HasKey(SavedPipelineKey)) return;

            string originalGuid = EditorPrefs.GetString(SavedPipelineKey);
            RenderPipelineAsset original = null;
            if (originalGuid != NoOverride)
            {
                original = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(originalGuid));
                if (original == null)
                {
                    Debug.LogError($"[SagaFurnace] The pipeline asset to restore (GUID {originalGuid}) is gone; set the quality level's render pipeline by hand");
                    EditorPrefs.DeleteKey(SavedPipelineKey);
                    return;
                }
            }

            QualitySettings.renderPipeline = original;
            EditorPrefs.DeleteKey(SavedPipelineKey);
            SceneView.RepaintAll();
        }
    }
}
