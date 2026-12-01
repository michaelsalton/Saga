using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Saga.Tools.Editor
{
    // Project Settings > Saga: what a project needs before Saga works in it, each with a fix, plus which configs are the project's own
    static class SagaProjectSetup
    {
        const string SettingsPath = "Project/Saga";
        const string PackageRoot = "Packages/com.saltbox.saga";
        // the package's fallbacks; a project override lives at Resources/Saga/<name> and wins
        const string DefaultsFolder = PackageRoot + "/Defaults/Resources/SagaDefaults";
        const string OverrideFolder = "Assets/Saga/Resources/Saga";
        // where fixes put the project's own copies, since an installed package is read-only
        const string ProjectSettingsFolder = "Assets/Saga/Settings";
        const string LocaleFolder = "Assets/Saga/Localization";
        // GUIDs of the package's SagaRPAsset and SagaRenderer, the starting point for the project's copy
        const string SagaPipelineGuid = "931e7a5dc5ed1004c92deb18f08281e8";
        const string SagaRendererGuid = "6738b89873dbb5442a9171bc78b2afc2";
        const string SagaUITable = "SagaUI";
        const string DefaultLocaleCode = "en-US";

        // loaded by name at runtime, so a build only keeps them if they're listed in Always Included Shaders
        static readonly string[] ShadersFoundByName = { "Hidden/Saga/BufferView" };

        // configs Saga loads by name; the loaders try Resources/Saga/<name> first
        static readonly (string name, string purpose)[] Configs =
        {
            ("AudioConfig", "mixer and buses"),
            ("LoadingScreenSettings", "loading cover, tips, fade timing"),
            ("ShaderWarmupSettings", "this game's traced pipeline states"),
        };

        class Check
        {
            public string Title;
            public string Why;
            public Func<bool> Passes;
            public string FixLabel;
            public Action Fix;
            // not needed to run, so shown as advice instead of a problem
            public bool Optional;
        }

        static readonly List<Check> checks = new()
        {
            new Check
            {
                Title = "Linear color space",
                Why = "Saga's lighting is physically based; in Gamma space every light and every blend is computed on the wrong curve.",
                Passes = () => PlayerSettings.colorSpace == ColorSpace.Linear,
                FixLabel = "Switch to Linear",
                Fix = () => PlayerSettings.colorSpace = ColorSpace.Linear,
            },
            new Check
            {
                Title = "Input System enabled",
                Why = "Saga reads every control through the Input System package; the old Input Manager alone gives it nothing.",
                Passes = () =>
                {
#if ENABLE_INPUT_SYSTEM
                    return true;
#else
                    return false;
#endif
                },
                FixLabel = "Open Player settings",
                Fix = () => SettingsService.OpenProjectSettings("Project/Player"),
            },
            new Check
            {
                Title = "URP is the render pipeline, on every quality level",
                Why = "Saga's shaders and render features are URP passes; any other pipeline draws them pink or not at all.",
                Passes = UsesUrpEverywhere,
                FixLabel = "Use a copy of Saga's pipeline",
                Fix = AssignSagaPipeline,
            },
            new Check
            {
                Title = "Saga's renderer features on every renderer",
                Why = "A project that kept its own URP asset has none of Saga's passes: no screen-space GI, no menu backdrop blur, no underwater view. The shaders still draw, but without what those passes feed them.",
                Passes = RenderersHaveSagaFeatures,
                FixLabel = "Add missing features",
                Fix = AddSagaFeatures,
            },
            new Check
            {
                Title = "Localization settings exist",
                Why = "Every menu label is bound to the SagaUI string table; with no Localization settings, nothing resolves and labels throw.",
                Passes = () => LocalizationEditorSettings.ActiveLocalizationSettings != null,
                FixLabel = "Create Localization settings",
                Fix = CreateLocalizationSettings,
            },
            new Check
            {
                Title = "A locale exists, and startup picks one",
                Why = "If the project locale names a language that isn't in the project, no language gets selected and every binding fails with \"SelectedLocale is null\".",
                Passes = HasSelectableLocale,
                FixLabel = $"Add {DefaultLocaleCode} and select it",
                Fix = EnsureDefaultLocale,
            },
            new Check
            {
                Title = "SagaUI tables registered and preloaded",
                Why = "Localization loads tables through this project's Addressables; a table that isn't registered there can't be found, and one that isn't preloaded shows blank labels for a frame.",
                Passes = SagaTablesRegistered,
                FixLabel = "Register SagaUI",
                Fix = RegisterSagaTables,
            },
            new Check
            {
                Title = "Saga's menu strings present",
                Why = "A key missing from the table shows as \"No translation found\" in the menu.",
                Passes = () => SagaStringSeeder.MissingCount() == 0,
                FixLabel = "Add missing strings",
                Fix = SagaStringSeeder.Seed,
            },
            new Check
            {
                Title = "Debug view shader kept in builds",
                Why = "The console's \"view buffer\" loads it by name, and a build only ships shaders something references.",
                Passes = () => Array.TrueForAll(ShadersFoundByName, IsAlwaysIncluded),
                FixLabel = "Add to Always Included Shaders",
                Fix = AddAlwaysIncludedShaders,
                Optional = true,
            },
            new Check
            {
                Title = "Frame Timing Stats on",
                Why = "Without it the frame graph shows total frame time but can't split it into CPU and GPU.",
                Passes = () => PlayerSettings.enableFrameTimingStats,
                FixLabel = "Turn on",
                Fix = () => PlayerSettings.enableFrameTimingStats = true,
                Optional = true,
            },
        };

        [MenuItem("Saga/Project Setup", priority = 0)]
        static void Open() => SettingsService.OpenProjectSettings(SettingsPath);

        [SettingsProvider]
        static SettingsProvider Create() => new(SettingsPath, SettingsScope.Project)
        {
            label = "Saga",
            guiHandler = _ => Draw(),
            keywords = new HashSet<string> { "Saga", "setup", "URP", "localization", "pipeline", "override" },
        };

        static Vector2 scroll;
        static readonly HashSet<string> loggedFailures = new();

        static void Draw()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Setup", EditorStyles.boldLabel);
            foreach (var check in checks) DrawCheck(check);

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Configuration", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Saga loads each of these by name. The project's copy under Resources/Saga wins; without one, the package's default is used. Make a copy to change it for this game.", MessageType.None);
            foreach (var (name, purpose) in Configs) DrawConfig(name, purpose);

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Scene", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Create Saga Scene copies the Demo scene, importing the Demo sample first if it isn't in the project. GameObject > Saga adds the game UI, the main menu UI or the player to the open scene.", MessageType.None);
            // deferred out of the GUI pass: replacing the open scene and showing a modal dialog mid-layout breaks the layout stack
            if (GUILayout.Button("Create Saga Scene", GUILayout.Width(230))) EditorApplication.delayCall += SagaSceneCreator.CreateScene;
            EditorGUILayout.EndScrollView();
        }

        static void DrawCheck(Check check)
        {
            bool passes;
            // a check that throws (a package missing, an API that moved) reads as failing instead of breaking the whole page
            try { passes = check.Passes(); }
            catch (Exception exception)
            {
                passes = false;
                // the page repaints constantly; once per check is enough to see what broke
                if (loggedFailures.Add(check.Title)) Debug.LogException(exception);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                string mark = passes ? "OK" : check.Optional ? "Optional" : "Needs fixing";
                EditorGUILayout.LabelField(mark, GUILayout.Width(90));
                EditorGUILayout.LabelField(check.Title, EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(passes))
                {
                    if (GUILayout.Button(check.FixLabel, GUILayout.Width(230))) RunFix(check);
                }
            }
            if (!passes) EditorGUILayout.HelpBox(check.Why, check.Optional ? MessageType.Info : MessageType.Warning);
        }

        static void RunFix(Check check)
        {
            try
            {
                check.Fix();
                AssetDatabase.SaveAssets();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Saga setup", $"\"{check.FixLabel}\" failed: {exception.Message}\nSee the Console for details.", "OK");
            }
        }

        static void DrawConfig(string name, string purpose)
        {
            string overridePath = $"{OverrideFolder}/{name}.asset";
            string defaultPath = $"{DefaultsFolder}/{name}.asset";
            var projectCopy = FindProjectOverride(name);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"{name} ({purpose})", GUILayout.MinWidth(260));
                EditorGUILayout.LabelField(projectCopy != null ? "project copy" : "package default", GUILayout.Width(110));
                if (projectCopy != null)
                {
                    if (GUILayout.Button("Select", GUILayout.Width(150))) Select(projectCopy);
                }
                else if (GUILayout.Button("Create project copy", GUILayout.Width(150)))
                {
                    EnsureFolder(OverrideFolder);
                    if (AssetDatabase.CopyAsset(defaultPath, overridePath)) Select(AssetDatabase.LoadMainAssetAtPath(overridePath));
                    else Debug.LogError($"[Saga] Couldn't copy {defaultPath} to {overridePath}.");
                }
            }
        }

        // any Resources/Saga/<name> in the project counts, the same as the runtime lookup
        static Object FindProjectOverride(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets(name, new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
                if (path.EndsWith($"/Resources/Saga/{name}.asset")) return AssetDatabase.LoadMainAssetAtPath(path);
            }
            return null;
        }

        static bool UsesUrpEverywhere()
        {
            var defaultPipeline = GraphicsSettings.defaultRenderPipeline;
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                var levelPipeline = QualitySettings.GetRenderPipelineAssetAt(level);
                // a level with no pipeline of its own falls back to the default, and with no default either, to the Built-in pipeline
                var effectivePipeline = levelPipeline != null ? levelPipeline : defaultPipeline;
                if (effectivePipeline is not UniversalRenderPipelineAsset) return false;
            }
            return true;
        }

        // a copy in the project, not the package's own asset: the package is read-only once installed, and the pipeline asset is edited constantly
        static void AssignSagaPipeline()
        {
            var pipeline = CopySagaPipeline();
            if (pipeline == null) return;
            GraphicsSettings.defaultRenderPipeline = pipeline;

            // each quality level can carry its own pipeline, which overrides the default; point every level at the copy
            var qualitySettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            SerializedProperty levels = qualitySettings.FindProperty("m_QualitySettings");
            for (int i = 0; i < levels.arraySize; i++) levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
            qualitySettings.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Saga] Every quality level now uses {AssetDatabase.GetAssetPath(pipeline)}.");
        }

        static UniversalRenderPipelineAsset CopySagaPipeline()
        {
            string pipelinePath = $"{ProjectSettingsFolder}/SagaRPAsset.asset";
            string rendererPath = $"{ProjectSettingsFolder}/SagaRenderer.asset";
            var existing = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (existing != null) return existing;

            EnsureFolder(ProjectSettingsFolder);
            string sourceRenderer = AssetDatabase.GUIDToAssetPath(SagaRendererGuid);
            string sourcePipeline = AssetDatabase.GUIDToAssetPath(SagaPipelineGuid);
            if (!AssetDatabase.CopyAsset(sourceRenderer, rendererPath) || !AssetDatabase.CopyAsset(sourcePipeline, pipelinePath))
            {
                Debug.LogError("[Saga] Couldn't copy Saga's pipeline and renderer into the project.");
                return null;
            }

            // the copied pipeline still lists the package's renderer; point it at the project's copy so the two are edited together
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererPath);
            var originalRenderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(sourceRenderer);
            var serializedPipeline = new SerializedObject(pipeline);
            SerializedProperty rendererList = serializedPipeline.FindProperty("m_RendererDataList");
            for (int i = 0; i < rendererList.arraySize; i++)
            {
                SerializedProperty entry = rendererList.GetArrayElementAtIndex(i);
                if (entry.objectReferenceValue == originalRenderer) entry.objectReferenceValue = renderer;
            }
            serializedPipeline.ApplyModifiedPropertiesWithoutUndo();
            return pipeline;
        }

        // every renderer the game can draw with: each one listed by the default pipeline or by a quality level's own pipeline
        static List<ScriptableRendererData> ProjectRenderers()
        {
            var pipelines = new HashSet<UniversalRenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultPipeline) pipelines.Add(defaultPipeline);
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(level) is UniversalRenderPipelineAsset levelPipeline) pipelines.Add(levelPipeline);
            }

            var renderers = new List<ScriptableRendererData>();
            foreach (var pipeline in pipelines)
            {
                SerializedProperty rendererList = new SerializedObject(pipeline).FindProperty("m_RendererDataList");
                for (int i = 0; i < rendererList.arraySize; i++)
                {
                    if (rendererList.GetArrayElementAtIndex(i).objectReferenceValue is ScriptableRendererData renderer && !renderers.Contains(renderer)) renderers.Add(renderer);
                }
            }
            return renderers;
        }

        // only Saga's own features on the package's renderer; URP's built-ins there (SSAO) stay the project's choice
        static List<ScriptableRendererFeature> SagaFeatures()
        {
            var features = new List<ScriptableRendererFeature>();
            var sagaRenderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(AssetDatabase.GUIDToAssetPath(SagaRendererGuid));
            if (sagaRenderer == null) return features;
            foreach (var feature in sagaRenderer.rendererFeatures)
            {
                if (feature != null && feature.GetType().Namespace?.StartsWith("Saga") == true) features.Add(feature);
            }
            return features;
        }

        static bool HasFeature(ScriptableRendererData renderer, Type featureType)
        {
            foreach (var feature in renderer.rendererFeatures)
            {
                if (feature != null && feature.GetType() == featureType) return true;
            }
            return false;
        }

        static bool RenderersHaveSagaFeatures()
        {
            var features = SagaFeatures();
            foreach (var renderer in ProjectRenderers())
            {
                foreach (var feature in features)
                {
                    if (!HasFeature(renderer, feature.GetType())) return false;
                }
            }
            return true;
        }

        // the steps URP's renderer inspector takes for Add Renderer Feature, starting from a copy of the package's feature so its tuned settings and shader references come along
        static void AddSagaFeatures()
        {
            var features = SagaFeatures();
            foreach (var renderer in ProjectRenderers())
            {
                string rendererPath = AssetDatabase.GetAssetPath(renderer);
                // an installed package is read-only, so a renderer inside one can't take new sub-assets
                if (!rendererPath.StartsWith("Assets/"))
                {
                    Debug.LogWarning($"[Saga] {rendererPath} isn't in Assets, so Saga's features weren't added to it. Use \"Use a copy of Saga's pipeline\" or move the renderer into Assets.");
                    continue;
                }

                var serializedRenderer = new SerializedObject(renderer);
                SerializedProperty featureList = serializedRenderer.FindProperty("m_RendererFeatures");
                SerializedProperty featureMap = serializedRenderer.FindProperty("m_RendererFeatureMap");
                var added = new List<string>();
                foreach (var source in features)
                {
                    if (HasFeature(renderer, source.GetType())) continue;
                    // a sub-asset belongs to one file, so the renderer gets its own copy rather than a reference into the package
                    var copy = Object.Instantiate(source);
                    copy.name = source.name;
                    copy.hideFlags |= HideFlags.HideInHierarchy;
                    AssetDatabase.AddObjectToAsset(copy, renderer);
                    // URP stores each feature's local file id beside the reference, and relinks by it when the reference is lost (say, while the feature's script fails to compile)
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(copy, out string _, out long localId);
                    featureList.arraySize++;
                    featureList.GetArrayElementAtIndex(featureList.arraySize - 1).objectReferenceValue = copy;
                    featureMap.arraySize++;
                    featureMap.GetArrayElementAtIndex(featureMap.arraySize - 1).longValue = localId;
                    added.Add(source.name);
                }
                serializedRenderer.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(renderer);
                if (added.Count > 0) Debug.Log($"[Saga] Added {string.Join(", ", added)} to {rendererPath}.");
            }
        }

        static void CreateLocalizationSettings()
        {
            EnsureFolder(ProjectSettingsFolder);
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            AssetDatabase.CreateAsset(settings, $"{ProjectSettingsFolder}/LocalizationSettings.asset");
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        }

        static bool HasSelectableLocale()
        {
            var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (settings == null) return false;
            var locales = LocalizationEditorSettings.GetLocales();
            string projectLocale = new SerializedObject(settings).FindProperty("m_ProjectLocaleIdentifier.m_Code").stringValue;
            foreach (var locale in locales)
            {
                if (locale != null && locale.Identifier.Code == projectLocale) return true;
            }
            return false;
        }

        // the startup chain ends at the Specific Locale selector; pointing it and the project locale at a locale that exists means the chain always lands somewhere
        static void EnsureDefaultLocale()
        {
            var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (settings == null) CreateLocalizationSettings();
            settings = LocalizationEditorSettings.ActiveLocalizationSettings;

            Locale chosen = null;
            foreach (var locale in LocalizationEditorSettings.GetLocales())
            {
                if (locale != null && locale.Identifier.Code == DefaultLocaleCode) chosen = locale;
            }
            if (chosen == null)
            {
                EnsureFolder(LocaleFolder);
                chosen = Locale.CreateLocale(new LocaleIdentifier(DefaultLocaleCode));
                // CreateLocale(LocaleIdentifier) only fills LocaleName; the asset filename comes from Object.name, which starts empty
                chosen.name = chosen.LocaleName;
                AssetDatabase.CreateAsset(chosen, $"{LocaleFolder}/{chosen.name}.asset");
                LocalizationEditorSettings.AddLocale(chosen);
            }

            var serializedSettings = new SerializedObject(settings);
            serializedSettings.FindProperty("m_ProjectLocaleIdentifier.m_Code").stringValue = DefaultLocaleCode;
            SerializedProperty selectors = serializedSettings.FindProperty("m_StartupSelectors");
            for (int i = 0; i < selectors.arraySize; i++)
            {
                SerializedProperty code = selectors.GetArrayElementAtIndex(i).FindPropertyRelative("m_LocaleId.m_Code");
                if (code != null) code.stringValue = DefaultLocaleCode;
            }
            serializedSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        static bool SagaTablesRegistered()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(SagaUITable);
            if (collection == null) return false;
            foreach (var locale in LocalizationEditorSettings.GetLocales())
            {
                if (locale == null) continue;
                var table = collection.GetTable(locale.Identifier);
                if (table == null || !LocalizationEditorSettings.GetPreloadTableFlag(table)) return false;
            }
            return true;
        }

        // a table per locale, each registered with this project's Addressables and preloaded
        static void RegisterSagaTables()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(SagaUITable);
            if (collection == null) throw new InvalidOperationException("The SagaUI string table collection isn't in the project. Is the Saga package installed?");
            foreach (var locale in LocalizationEditorSettings.GetLocales())
            {
                if (locale == null || collection.GetTable(locale.Identifier) != null) continue;
                // a new language's table goes in the project; an installed package can't take new files
                EnsureFolder(LocaleFolder);
                collection.AddNewTable(locale.Identifier, $"{LocaleFolder}/{SagaUITable}_{locale.Identifier.Code}.asset");
            }
            // registration first: setting the preload flag on a table Addressables doesn't know throws
            collection.RefreshAddressables();
            foreach (var locale in LocalizationEditorSettings.GetLocales())
            {
                var table = locale != null ? collection.GetTable(locale.Identifier) : null;
                if (table != null) LocalizationEditorSettings.SetPreloadTableFlag(table, true);
            }
        }

        static bool IsAlwaysIncluded(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) return false;
            SerializedProperty included = new SerializedObject(GraphicsSettings.GetGraphicsSettings()).FindProperty("m_AlwaysIncludedShaders");
            for (int i = 0; i < included.arraySize; i++)
            {
                if (included.GetArrayElementAtIndex(i).objectReferenceValue == shader) return true;
            }
            return false;
        }

        static void AddAlwaysIncludedShaders()
        {
            var graphicsSettings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            SerializedProperty included = graphicsSettings.FindProperty("m_AlwaysIncludedShaders");
            foreach (string shaderName in ShadersFoundByName)
            {
                var shader = Shader.Find(shaderName);
                if (shader == null || IsAlwaysIncluded(shaderName)) continue;
                included.arraySize++;
                included.GetArrayElementAtIndex(included.arraySize - 1).objectReferenceValue = shader;
            }
            graphicsSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Select(Object asset)
        {
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        internal static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folderPath));
        }
    }
}
