using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Saga.Tools.Editor
{
    // copies the Demo sample's Saga scene to a new path and opens it; the copy keeps the Demo's hierarchy and references the imported sample's assets
    public static class SagaSceneCreator
    {
        const string PackageName = "com.saltbox.saga";
        const string DemoSampleName = "Demo";
        // GUID of Samples~/Demo/App/Scenes/Saga.unity; sample import copies the .meta, so the imported scene keeps it
        const string TemplateGuid = "246f52ca5eac67546bed2f7bd66802f8";

        [MenuItem("Saga/Create Scene...")]
        public static void CreateScene()
        {
            string templatePath = FindOrImportTemplate();
            if (string.IsNullOrEmpty(templatePath)) return;

            // false when the save prompt is cancelled
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string activePath = SceneManager.GetActiveScene().path;
            // start the dialog next to the current scene, unless that's untitled or inside the sample
            string startFolder = activePath.StartsWith("Assets/") && !activePath.StartsWith("Assets/Samples/")
                ? Path.GetDirectoryName(activePath).Replace('\\', '/')
                : "Assets";

            // empty string means the dialog was cancelled
            string newPath = EditorUtility.SaveFilePanelInProject("Create Saga Scene", "NewScene", "unity", "Name the new scene", startFolder);
            if (string.IsNullOrEmpty(newPath)) return;

            // the dialog already confirmed the overwrite; CopyAsset won't replace an existing file on its own
            if (File.Exists(newPath)) AssetDatabase.DeleteAsset(newPath);

            if (!AssetDatabase.CopyAsset(templatePath, newPath))
            {
                Debug.LogError($"[SagaSceneCreator] Failed to copy {templatePath} to {newPath}");
                return;
            }

            EditorSceneManager.OpenScene(newPath, OpenSceneMode.Single);
        }

        // looked up by GUID first, so a Demo imported under any version's folder, or moved, is reused instead of imported a second time with clashing GUIDs
        static string FindOrImportTemplate()
        {
            string templatePath = AssetDatabase.GUIDToAssetPath(TemplateGuid);
            if (!string.IsNullOrEmpty(templatePath)) return templatePath;

            var package = PackageInfo.FindForPackageName(PackageName);
            Sample demo = default;
            if (package != null) demo = Sample.FindByPackage(PackageName, package.version).FirstOrDefault(sample => sample.displayName == DemoSampleName);
            // Sample is a struct, so a missing one comes back as the default with no name
            if (string.IsNullOrEmpty(demo.displayName))
            {
                Debug.LogError($"[SagaSceneCreator] The {DemoSampleName} sample isn't in {PackageName}'s package.json.");
                return null;
            }

            bool import = EditorUtility.DisplayDialog("Create Saga Scene",
                $"New scenes are copies of the Demo scene and use the Demo sample's assets, which aren't in this project yet.\n\nImport the Demo sample (about 1.7 GB) into {demo.importPath}?",
                "Import", "Cancel");
            if (!import) return null;

            if (!demo.Import(Sample.ImportOptions.HideImportWindow))
            {
                Debug.LogError("[SagaSceneCreator] The Demo sample failed to import.");
                return null;
            }
            // the copied files have to be in the AssetDatabase before their GUIDs resolve
            AssetDatabase.Refresh();

            templatePath = AssetDatabase.GUIDToAssetPath(TemplateGuid);
            if (string.IsNullOrEmpty(templatePath)) Debug.LogError("[SagaSceneCreator] The Demo sample imported, but its Saga scene isn't in it.");
            return templatePath;
        }
    }
}
