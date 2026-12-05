using System.Collections.Generic;
using Saga.Gameplay;
using Saga.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Saga.Tools.Editor
{
    // the game UI, main menu UI and player as prefabs, so a new scene gets a working setup from three menu items instead of wiring forty components
    static class SagaPrefabs
    {
        const string PackageRoot = "Packages/com.saltbox.saga";
        const string PrefabFolder = PackageRoot + "/Showcase/Prefabs";
        internal const string GameUIPath = PrefabFolder + "/SagaGameUI.prefab";
        internal const string MainMenuUIPath = PrefabFolder + "/SagaMainMenuUI.prefab";
        internal const string PlayerPath = PrefabFolder + "/SagaPlayer.prefab";

        [MenuItem("GameObject/Saga/Game UI", false, 10)]
        static void AddGameUI(MenuCommand command) => AddToScene(GameUIPath, command);

        [MenuItem("GameObject/Saga/Main Menu UI", false, 11)]
        static void AddMainMenuUI(MenuCommand command) => AddToScene(MainMenuUIPath, command);

        [MenuItem("GameObject/Saga/Player", false, 12)]
        static void AddPlayer(MenuCommand command) => AddToScene(PlayerPath, command);

        static void AddToScene(string prefabPath, MenuCommand command)
        {
            var prefab = Load(prefabPath);
            if (prefab == null) return;
            var instance = Instantiate(prefab, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(instance, $"Add {prefab.name}");
            Selection.activeObject = instance;
        }

        // null, with a dialog saying how to make it, while the prefab hasn't been saved into the package yet
        internal static GameObject Load(string prefabPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) EditorUtility.DisplayDialog("Saga", $"{prefabPath} doesn't exist yet. In the Saga testbed, open the Saga scene and run Saga > Development > Save Prefabs From Open Scene.", "OK");
            return prefab;
        }

        internal static GameObject Instantiate(GameObject prefab, GameObject parent)
        {
            // linked to the package's prefab, so a Saga update reaches every scene that uses it
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            GameObjectUtility.SetParentAndAlign(instance, parent);
            return instance;
        }

        // for Saga's own development: run in the testbed with the Saga scene (and then the MainMenu scene) open
        [MenuItem("Saga/Development/Save Prefabs From Open Scene")]
        static void SaveFromOpenScene()
        {
            int saved = 0;
            foreach (var root in Object.FindObjectsByType<UIRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // the two UI setups are told apart by their controller: the game has a pause menu, the menu scene a main menu
                if (root.GetComponent<PauseController>() != null) saved += Save(root.gameObject, GameUIPath) ? 1 : 0;
                else if (root.GetComponent<MainMenuController>() != null) saved += Save(root.gameObject, MainMenuUIPath) ? 1 : 0;
            }
            var player = Object.FindAnyObjectByType<PlayerMotor>(FindObjectsInactive.Include);
            if (player != null) saved += Save(player.gameObject, PlayerPath) ? 1 : 0;
            Debug.Log($"[SagaPrefabs] Saved {saved} prefab(s) to {PrefabFolder}.");
        }

        static bool Save(GameObject source, string path)
        {
            SagaProjectSetup.EnsureFolder(PrefabFolder);
            // an unlinked copy: saving a prefab instance directly would make a variant of the testbed's prefab, which other projects don't have
            var copy = Object.Instantiate(source);
            copy.name = source.name;
            // references to other scene objects can't live in a prefab and are dropped here; the components find them at runtime instead
            PrefabUtility.SaveAsPrefabAsset(copy, path, out bool success);
            Object.DestroyImmediate(copy);
            if (!success)
            {
                Debug.LogError($"[SagaPrefabs] Couldn't save {path}.");
                return false;
            }
            WarnAboutOutsideDependencies(path);
            return true;
        }

        // a prefab that uses a testbed material or clip works in the testbed and shows missing references everywhere else
        static void WarnAboutOutsideDependencies(string prefabPath)
        {
            var outside = new List<string>();
            foreach (string dependency in AssetDatabase.GetDependencies(prefabPath, true))
            {
                // the package itself and Unity's own packages travel with any project that installs Saga
                if (dependency.StartsWith(PackageRoot) || dependency.StartsWith("Packages/com.unity.")) continue;
                outside.Add(dependency);
            }
            if (outside.Count > 0) Debug.LogWarning($"[SagaPrefabs] {prefabPath} uses assets outside the package, which other projects won't have:\n" + string.Join("\n", outside), AssetDatabase.LoadMainAssetAtPath(prefabPath));
        }
    }
}
