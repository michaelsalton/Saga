using System.Collections.Generic;
using Saga.World;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Saga.World.Editor
{
    [CustomEditor(typeof(SagaPath))]
    [CanEditMultipleObjects]
    public class SagaPathEditor : UnityEditor.Editor
    {
        SerializedProperty container;
        SerializedProperty terrain;
        SerializedProperty profile;

        void OnEnable()
        {
            container = serializedObject.FindProperty("container");
            terrain = serializedObject.FindProperty("terrain");
            profile = serializedObject.FindProperty("profile");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.PropertyField(container);
            EditorGUILayout.PropertyField(terrain);

            // the profile's fields drawn flat, so its headers read as sections instead of hiding behind a foldout
            SerializedProperty field = profile.Copy();
            SerializedProperty end = profile.GetEndProperty();
            bool more = field.NextVisible(true);
            while (more && !SerializedProperty.EqualContents(field, end))
            {
                EditorGUILayout.PropertyField(field, true);
                more = field.NextVisible(false);
            }

            serializedObject.ApplyModifiedProperties();

            foreach (SagaPath path in targets)
            {
                if (path.ShoulderBlocked)
                    EditorGUILayout.HelpBox($"{path.name}: the shoulder needs the dirt on Paint Slot 2, since slot 2 lies over slot 1. Move the dirt material to slot 2 and the worn-grass material to slot 1 on the terrain.", MessageType.Warning);
            }

            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            bool show = EditorGUILayout.Toggle(new GUIContent("Show Preview", "Draws the footprint Build would stamp in the Scene view, and the width outline while editing width points."), ShowPreview);
            if (EditorGUI.EndChangeCheck())
            {
                ShowPreview = show;
                // the Scene view only redraws on its own events, so without this the lines stay until the mouse moves over it
                SceneView.RepaintAll();
            }

            // width points live on the splines, so the tool edits them in the Scene view rather than here
            using (new EditorGUI.DisabledScope(targets.Length > 1))
            {
                bool editing = ToolManager.activeToolType == typeof(SagaPathWidthTool);
                if (GUILayout.Button(editing ? "Stop Editing Width" : "Edit Width Points"))
                {
                    if (editing)
                        ToolManager.RestorePreviousPersistentTool();
                    else
                        ToolManager.SetActiveTool<SagaPathWidthTool>();
                }
            }

            // after applying, so the button sees this frame's edits as pending
            EditorGUILayout.Space();
            foreach (SagaPath path in targets)
            {
                using (new EditorGUI.DisabledScope(!path.NeedsBuild))
                {
                    if (GUILayout.Button(targets.Length > 1 ? $"Build {path.name}" : "Build"))
                        Build(path);
                }
            }
            if (!HasPendingChanges())
                EditorGUILayout.LabelField("The terrain matches the spline and settings.", EditorStyles.wordWrappedMiniLabel);
        }

        const string ShowPreviewKey = "Saga.Path.ShowPreview";

        // per user and machine, so toggling a debug view never dirties the scene or reaches anyone else; shared with the width tool's outline
        internal static bool ShowPreview
        {
            get => EditorPrefs.GetBool(ShowPreviewKey, true);
            set => EditorPrefs.SetBool(ShowPreviewKey, value);
        }

        static readonly Color CentreColor = new Color(1f, 1f, 1f, 0.6f);
        static readonly Color DirtColor = new Color(1f, 0.6f, 0.2f, 0.95f);
        static readonly Color ShoulderColor = new Color(0.75f, 0.9f, 0.3f, 0.8f);
        static readonly Color BankColor = new Color(0.4f, 0.7f, 1f, 0.6f);

        // one per inspected path, so selecting several keeps each trace cached
        readonly Dictionary<SagaPath, SagaPathPreview> previews = new Dictionary<SagaPath, SagaPathPreview>();

        // the footprint the current spline and settings would stamp, before Build; slope narrowing and bank asymmetry depend on the terrain and only show after Build
        void OnSceneGUI()
        {
            if (!ShowPreview || Event.current.type != EventType.Repaint)
                return;
            var path = (SagaPath)target;
            if (path.Container == null)
                return;
            if (!previews.TryGetValue(path, out SagaPathPreview preview))
                previews[path] = preview = new SagaPathPreview();
            // retraced only when the spline, settings, terrain or a joining path changed; tracing a long path costs more than one repaint should
            preview.RefreshIfNeeded(path);

            Handles.color = CentreColor;
            foreach (Vector3[] centreline in preview.Centrelines)
                Handles.DrawPolyLine(centreline);
            // segment pairs from marching squares, drawn in one call each
            Handles.color = DirtColor;
            Handles.DrawLines(preview.DirtEdge);
            Handles.color = ShoulderColor;
            Handles.DrawLines(preview.ShoulderEdge);
            Handles.color = BankColor;
            Handles.DrawLines(preview.BankEdge);
        }

        bool HasPendingChanges()
        {
            foreach (SagaPath path in targets)
            {
                if (path.NeedsBuild)
                    return true;
            }
            return false;
        }

        static void Build(SagaPath path)
        {
            path.Build();
            // Build writes the snapshot outside the serialized-property path, so the scene isn't dirtied and saving would drop it
            if (EditorApplication.isPlaying)
                return;
            PrefabUtility.RecordPrefabInstancePropertyModifications(path);
            EditorSceneManager.MarkSceneDirty(path.gameObject.scene);
        }
    }
}
