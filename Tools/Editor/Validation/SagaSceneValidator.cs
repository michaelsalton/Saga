using System;
using System.Collections.Generic;
using System.Linq;
using Saga.Gameplay;
using Saga.Rendering;
using Saga.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Saga.Tools.Editor
{
    // problems in a scene that Unity doesn't flag until Play, if at all: Saga components wired for a scene they aren't in
    public static class SagaSceneValidator
    {
        // the Input System UI module's EventSystem lives in the uGUI assembly, which Saga's editor code doesn't reference for this one name
        const string EventSystemTypeName = "UnityEngine.EventSystems.EventSystem";

        public static List<ValidationIssue> Validate(Scene scene)
        {
            var issues = new List<ValidationIssue>();
            if (!scene.IsValid() || !scene.isLoaded) return issues;

            CheckMissingScripts(scene, issues);
            CheckUI(scene, issues);
            CheckSingletons(scene, issues);
            CheckSaving(scene, issues);
            CheckCatalogs(scene, issues);
            CheckCameras(scene, issues);
            CheckReflectionProbes(scene, issues);
            return issues;
        }

        static void CheckMissingScripts(Scene scene, List<ValidationIssue> issues)
        {
            foreach (var transform in FindInScene<Transform>(scene))
            {
                var gameObject = transform.gameObject;
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(gameObject);
                if (missing == 0) continue;
                // an instance can't drop a component its prefab has; the prefab has to be fixed instead
                bool inPrefab = PrefabUtility.IsPartOfPrefabInstance(gameObject);
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = $"\"{gameObject.name}\" has {missing} missing script{(missing == 1 ? "" : "s")}." + (inPrefab ? " It's part of a prefab instance; remove them in the prefab." : ""),
                    Context = gameObject,
                    FixLabel = inPrefab ? null : "Remove",
                    Fix = inPrefab ? null : () =>
                    {
                        Undo.RegisterCompleteObjectUndo(gameObject, "Remove Missing Scripts");
                        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(gameObject);
                    },
                });
            }
        }

        static void CheckUI(Scene scene, List<ValidationIssue> issues)
        {
            var roots = FindInScene<UIRoot>(scene);
            var mainMenus = FindInScene<MainMenuController>(scene);
            // the game UI is the pause menu and the game menu; the HUDs ride along on the same object
            var gameUI = FindInScene<PauseController>(scene).Cast<Component>().Concat(FindInScene<GameMenuController>(scene)).ToList();
            bool hasPlayer = FindInScene<PlayerMotor>(scene).Count > 0;

            if (roots.Count > 1)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = $"{roots.Count} UIRoots in one scene. Each draws its own panel and screen stack, so their menus can open over each other.",
                    Context = roots[1],
                });
            }

            foreach (var root in roots)
            {
                bool isMainMenu = root.GetComponent<MainMenuController>() != null;
                bool isGameUI = root.GetComponent<PauseController>() != null || root.GetComponent<GameMenuController>() != null;
                if (isMainMenu && isGameUI)
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Message = $"\"{root.name}\" has both the main menu and the game UI (pause or game menu). Use the Main Menu UI or the Game UI prefab, not both on one object.",
                        Context = root,
                    });
                }
                else if (!isMainMenu && !isGameUI)
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Warning,
                        Message = $"UIRoot \"{root.name}\" has no MainMenuController, PauseController or GameMenuController, so no menu ever opens on it.",
                        Context = root,
                    });
                }
            }

            // an Inspectable does nothing on its own; the Game UI's ObjectInspector is what opens it
            if (FindInScene<Inspectable>(scene).Count > 0 && FindInScene<ObjectInspector>(scene).Count == 0)
            {
                var host = FindInScene<PauseController>(scene).FirstOrDefault();
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = "This scene has Inspectable objects but no ObjectInspector, so using them does nothing. It belongs on the Game UI, next to NoteReader.",
                    Context = host != null ? (Object)host : FindInScene<Inspectable>(scene)[0],
                    FixLabel = host != null ? "Add Object Inspector" : null,
                    Fix = host != null ? () => Undo.AddComponent<ObjectInspector>(host.gameObject) : null,
                });
            }

            if (mainMenus.Count > 0 && gameUI.Count > 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = "This scene has the main menu and the game UI. Escape would open the pause menu over the main menu; a main menu scene should only have the Main Menu UI.",
                    Context = gameUI[0],
                });
            }
            else if (gameUI.Count > 0 && !hasPlayer)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = "The game UI is here but there's no player (PlayerMotor), so the HUDs and the pause menu's Save have nothing to work with. If this is a main menu scene, it needs the Main Menu UI instead.",
                    Context = gameUI[0],
                });
            }
        }

        static void CheckSingletons(Scene scene, List<ValidationIssue> issues)
        {
            var eventSystems = FindInScene<MonoBehaviour>(scene).Where(behaviour => behaviour != null && behaviour.GetType().FullName == EventSystemTypeName && behaviour.isActiveAndEnabled).ToList();
            if (eventSystems.Count > 1)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = $"{eventSystems.Count} active EventSystems. Unity uses one and warns every frame about the rest; delete the extras.",
                    Context = eventSystems[1],
                });
            }
            else if (eventSystems.Count == 0 && FindInScene<UIRoot>(scene).Count > 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = "There's a UIRoot but no active EventSystem, so gamepad and keyboard navigation won't reach the menus.",
                    Context = FindInScene<UIRoot>(scene)[0],
                });
            }

            var listeners = FindInScene<AudioListener>(scene).Where(listener => listener.isActiveAndEnabled).ToList();
            if (listeners.Count > 1)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = $"{listeners.Count} active AudioListeners. Unity only hears through one and warns about the others; keep the one on the main camera.",
                    Context = listeners[1],
                });
            }
        }

        static void CheckSaving(Scene scene, List<ValidationIssue> issues)
        {
            bool hasPlayer = FindInScene<PlayerMotor>(scene).Count > 0;
            bool isMainMenu = FindInScene<MainMenuController>(scene).Count > 0;

            foreach (var controller in FindInScene<SaveController>(scene))
            {
                if (isMainMenu || !hasPlayer)
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Message = isMainMenu
                            ? $"\"{controller.name}\" has a SaveController, but this is a main menu scene. The main menu loads saves without one; remove it."
                            : $"\"{controller.name}\" has a SaveController, but there's no player in this scene to save.",
                        Context = controller,
                    });
                }
                // it subscribes to the player's travel in OnEnable, so an empty field throws the moment the scene starts
                if (IsEmpty(controller, "travel"))
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Message = $"SaveController on \"{controller.name}\" has no Travel assigned; it throws a NullReferenceException as soon as the scene starts.",
                        Context = controller,
                    });
                }
            }

            foreach (var saveable in FindInScene<PlayerSaveable>(scene))
            {
                if (!IsEmpty(saveable, "player")) continue;
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = $"PlayerSaveable on \"{saveable.name}\" has no Player assigned, so every save skips the player's position.",
                    Context = saveable,
                });
            }
        }

        static void CheckCatalogs(Scene scene, List<ValidationIssue> issues)
        {
            var glossarySaveables = FindInScene<GlossarySaveable>(scene);
            // the journal's saveable marks a scene that saves the player's discoveries; the glossary belongs next to it
            foreach (var journal in FindInScene<JournalSaveable>(scene))
            {
                if (glossarySaveables.Count > 0) break;
                var catalog = OnlyAsset<GlossaryCatalog>();
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = $"\"{journal.name}\" saves the journal but nothing saves the glossary, so unlocked glossary entries are lost on load.",
                    Context = journal,
                    FixLabel = "Add Glossary Saveable",
                    Fix = () =>
                    {
                        var added = Undo.AddComponent<GlossarySaveable>(journal.gameObject);
                        if (catalog != null) Assign(added, "catalog", catalog);
                    },
                });
            }

            AddMissingCatalog<JournalSaveable, NoteCatalog>(scene, issues, "noteCatalog", "Note Catalog", "the journal");
            AddMissingCatalog<GlossarySaveable, GlossaryCatalog>(scene, issues, "catalog", "Glossary Catalog", "the glossary");
        }

        // a saveable whose catalog is empty saves fine and then can't load anything back
        static void AddMissingCatalog<TSaveable, TCatalog>(Scene scene, List<ValidationIssue> issues, string field, string label, string what)
            where TSaveable : Component where TCatalog : Object
        {
            foreach (var saveable in FindInScene<TSaveable>(scene))
            {
                if (!IsEmpty(saveable, field)) continue;
                // only one in the project is unambiguous; with several, the author picks
                var catalog = OnlyAsset<TCatalog>();
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = $"{typeof(TSaveable).Name} on \"{saveable.name}\" has no {label}, so {what} saves but can't be loaded back.",
                    Context = saveable,
                    FixLabel = catalog != null ? $"Assign {catalog.name}" : null,
                    Fix = catalog != null ? () => Assign(saveable, field, catalog) : null,
                });
            }
        }

        static T OnlyAsset<T>() where T : Object
        {
            var guids = AssetDatabase.FindAssets("t:" + typeof(T).Name);
            return guids.Length == 1 ? AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        }

        static void Assign(Object target, string field, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedProperties();
        }

        static void CheckCameras(Scene scene, List<ValidationIssue> issues)
        {
            // only enabled global or local volumes; a disabled one wouldn't show even with post-processing on
            if (!FindInScene<Volume>(scene).Any(volume => volume.isActiveAndEnabled)) return;
            foreach (var camera in FindInScene<Camera>(scene))
            {
                // render-texture cameras (mirrors, thumbnails) and overlays don't need their own post
                if (!camera.isActiveAndEnabled || camera.targetTexture != null) continue;
                var data = camera.GetComponent<UniversalAdditionalCameraData>();
                if (data == null || data.renderType != CameraRenderType.Base || data.renderPostProcessing) continue;
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = $"Camera \"{camera.name}\" has Post Processing off, but this scene has Volumes. Their tonemapping, bloom and colour grading won't show through it.",
                    Context = camera,
                    FixLabel = "Turn on",
                    Fix = () =>
                    {
                        Undo.RecordObject(data, "Turn On Post Processing");
                        data.renderPostProcessing = true;
                    },
                });
            }
        }

        static void CheckReflectionProbes(Scene scene, List<ValidationIssue> issues)
        {
            var timesOfDay = FindInScene<SagaTimeOfDay>(scene);
            var driven = new HashSet<Object>(timesOfDay.Select(time => new SerializedObject(time).FindProperty("reflectionProbe").objectReferenceValue).Where(probe => probe != null));
            foreach (var probe in FindInScene<ReflectionProbe>(scene))
            {
                if (probe.mode != ReflectionProbeMode.Realtime || probe.refreshMode != ReflectionProbeRefreshMode.ViaScripting || driven.Contains(probe)) continue;
                // one Time of Day with an empty slot is the obvious owner; otherwise it's the author's call
                var owner = timesOfDay.Count == 1 && IsEmpty(timesOfDay[0], "reflectionProbe") ? timesOfDay[0] : null;
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Message = $"Reflection probe \"{probe.name}\" is Realtime / Via Scripting, but no Saga Time Of Day renders it. It stays black, and shiny materials inside its box reflect black.",
                    Context = probe,
                    FixLabel = owner != null ? "Assign to Time of Day" : null,
                    Fix = owner != null ? () =>
                    {
                        var serialized = new SerializedObject(owner);
                        serialized.FindProperty("reflectionProbe").objectReferenceValue = probe;
                        serialized.ApplyModifiedProperties();
                    } : null,
                });
            }
        }

        // reads a private [SerializeField] the way the Inspector does, so the check needs no accessor on the component
        static bool IsEmpty(Object target, string field)
        {
            var property = new SerializedObject(target).FindProperty(field);
            return property != null && property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null;
        }

        // inactive objects included: a disabled duplicate is still a mistake waiting to be switched on
        static List<T> FindInScene<T>(Scene scene) where T : Component
        {
            var found = new List<T>();
            foreach (var root in scene.GetRootGameObjects()) found.AddRange(root.GetComponentsInChildren<T>(true));
            return found;
        }
    }

    // logs a saved scene's problems to the Console; clicking a line selects the object it's about
    [InitializeOnLoad]
    static class SagaSceneValidationOnSave
    {
        const string MenuPath = "Saga/Validate Scene On Save";
        const string PrefKey = "Saga.ValidateSceneOnSave";

        static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        static SagaSceneValidationOnSave() => EditorSceneManager.sceneSaved += OnSceneSaved;

        static void OnSceneSaved(Scene scene)
        {
            if (!Enabled) return;
            foreach (var issue in SagaSceneValidator.Validate(scene))
            {
                string line = $"[Saga] {scene.name}: {issue.Message} (Saga > Validate Scene to fix)";
                if (issue.Severity == ValidationSeverity.Error) Debug.LogError(line, issue.Context);
                else Debug.LogWarning(line, issue.Context);
            }
        }

        [MenuItem(MenuPath, priority = 101)]
        static void Toggle() => Enabled = !Enabled;

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }
    }
}
