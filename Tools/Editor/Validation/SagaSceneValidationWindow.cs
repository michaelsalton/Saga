using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Saga.Tools.Editor
{
    // Saga > Validate Scene: every open scene's problems, each with Select and, where the right answer is clear, Fix
    public class SagaSceneValidationWindow : EditorWindow
    {
        readonly List<(Scene scene, List<ValidationIssue> issues)> results = new();
        Vector2 scroll;

        [MenuItem("Saga/Validate Scene", priority = 100)]
        static void Open()
        {
            var window = GetWindow<SagaSceneValidationWindow>("Scene Validation");
            window.Revalidate();
        }

        void OnEnable()
        {
            Revalidate();
            // the list would go stale the moment a scene is opened, closed or edited in the hierarchy
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.sceneClosed += OnSceneClosed;
            EditorApplication.hierarchyChanged += Revalidate;
        }

        void OnDisable()
        {
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneClosed -= OnSceneClosed;
            EditorApplication.hierarchyChanged -= Revalidate;
        }

        void OnSceneOpened(Scene _, OpenSceneMode __) => Revalidate();

        void OnSceneClosed(Scene _) => Revalidate();

        void Revalidate()
        {
            results.Clear();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) results.Add((scene, SagaSceneValidator.Validate(scene)));
            }
            Repaint();
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Revalidate", EditorStyles.toolbarButton, GUILayout.Width(80))) Revalidate();
                GUILayout.FlexibleSpace();
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            bool fixedSomething = false;
            foreach (var (scene, issues) in results)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField(string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name, EditorStyles.boldLabel);
                if (issues.Count == 0)
                {
                    EditorGUILayout.HelpBox("No problems found.", MessageType.Info);
                    continue;
                }
                foreach (var issue in issues)
                {
                    if (!ValidationIssueGUI.Draw(issue)) continue;
                    EditorSceneManager.MarkSceneDirty(scene);
                    fixedSomething = true;
                }
            }
            EditorGUILayout.EndScrollView();

            // after the layout pass, so the list isn't rebuilt halfway through drawing it
            if (fixedSomething) EditorApplication.delayCall += Revalidate;
        }
    }
}
