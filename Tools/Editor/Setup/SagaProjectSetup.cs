using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Saga.Tools.Editor
{
    // Project Settings > Saga: what a project needs before Saga works in it, each with a fix
    static class SagaProjectSetup
    {
        const string SettingsPath = "Project/Saga";
        const string PackageRoot = "Packages/com.saltbox.saga";
        // where fixes put the project's own copies, since an installed package is read-only
        const string ProjectSettingsFolder = "Assets/Saga/Settings";
        // GUIDs of the package's SagaRPAsset and SagaRenderer, the starting point for the project's copy
        const string SagaPipelineGuid = "931e7a5dc5ed1004c92deb18f08281e8";
        const string SagaRendererGuid = "6738b89873dbb5442a9171bc78b2afc2";

        // loaded by name at runtime, so a build only keeps them if they're listed in Always Included Shaders
        static readonly string[] ShadersFoundByName = { "Hidden/Saga/BufferView" };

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
                Why = "Every menu label is bound to the SagaUI table; with no Localization settings, nothing resolves and labels throw.",
                Passes = () => SagaUITables.Settings() != null,
                FixLabel = "Open Localization settings",
                Fix = OpenLocalizationSettings,
            },
            new Check
            {
                Title = "A locale exists, and startup picks one",
                Why = "If the project locale names a language that isn't in the project, no language gets selected and every binding fails.",
                Passes = HasSelectableLocale,
                FixLabel = "Open Localization settings",
                Fix = OpenLocalizationSettings,
            },
            new Check
            {
                Title = "SagaUI has a table for every locale",
                Why = "A language with no SagaUI table shows every menu label as missing.",
                Passes = SagaUITables.CoverAllLocales,
                FixLabel = "Add missing tables",
                Fix = SagaUITables.AddMissingTables,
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
            EditorGUILayout.LabelField("Scene", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("GameObject > Saga adds the game UI, the main menu UI or the player to the open scene.", MessageType.None);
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

        // locales, the project locale and the startup selectors all live on Unity's own page
        static void OpenLocalizationSettings() => SettingsService.OpenProjectSettings("Project/Localization");

        static bool HasSelectableLocale()
        {
            var settings = SagaUITables.Settings();
            var projectLocale = settings != null ? settings.ProjectLocale : null;
            if (projectLocale == null) return false;
            foreach (var locale in settings.AvailableLocales)
            {
                if (locale != null && locale.Code == projectLocale.Code) return true;
            }
            return false;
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

        internal static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folderPath));
        }
    }
}
