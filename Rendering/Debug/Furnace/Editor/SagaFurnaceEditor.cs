using UnityEditor;
using UnityEngine;

namespace Saga.Rendering.Editor
{
    // the furnace's own fields, plus the shared debug-view controls so the test bench has everything in one inspector
    [CustomEditor(typeof(SagaFurnace))]
    class SagaFurnaceEditor : UnityEditor.Editor
    {
        void OnEnable() => SagaDebugViewSettings.Changed += Repaint;
        void OnDisable() => SagaDebugViewSettings.Changed -= Repaint;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            serializedObject.Update();
            DrawSwitch("environment", "Switch to HDRI", "Switch to Furnace");
            DrawViewToolbar();
            DrawMeasureButton();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Debug Views", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Shared with Saga > Debug Views; changes here apply in every scene until turned off.", MessageType.None);
            SagaDebugViewSettings.DrawControls();
        }

        // two-value enums only; the label names the state a click switches to
        void DrawSwitch(string propertyName, string switchToSecondLabel, string switchToFirstLabel)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            bool onFirst = property.enumValueIndex == 0;
            if (!GUILayout.Button(onFirst ? switchToSecondLabel : switchToFirstLabel, GUILayout.Height(28))) return;

            property.enumValueIndex = onFirst ? 1 : 0;
            ApplyAndRefresh();
        }

        // a toolbar rather than a toggle: several views, and every one should be one click away
        void DrawViewToolbar()
        {
            SerializedProperty view = serializedObject.FindProperty("view");
            int selected = GUILayout.Toolbar(view.enumValueIndex, view.enumDisplayNames, GUILayout.Height(28));
            if (selected == view.enumValueIndex) return;

            view.enumValueIndex = selected;
            ApplyAndRefresh();
        }

        // Grid only: the other views hide spheres or show the plane under them, and the grid camera would read those instead
        void DrawMeasureButton()
        {
            SerializedProperty view = serializedObject.FindProperty("view");
            bool inGridView = view.enumValueIndex == (int)SagaFurnaceView.Grid;

            using (new EditorGUI.DisabledScope(!inGridView))
            {
                if (!GUILayout.Button(inGridView ? "Measure Furnace (CSV + charts)" : "Measure Furnace (Grid view only)", GUILayout.Height(28))) return;
            }

            var gridCamera = serializedObject.FindProperty("gridCamera").objectReferenceValue as Camera;
            var sphereGrid = serializedObject.FindProperty("sphereGrid").objectReferenceValue as Transform;
            SerializedProperty environment = serializedObject.FindProperty("environment");
            SagaFurnaceMeasure.Measure(gridCamera, sphereGrid, environment.enumNames[environment.enumValueIndex]);
            // the render request can leave IMGUI's layout state mid-frame; exiting here keeps the inspector from logging a layout mismatch
            GUIUtility.ExitGUI();
        }

        void ApplyAndRefresh()
        {
            // goes through Undo and fires OnValidate, which flags the furnace for re-apply
            serializedObject.ApplyModifiedProperties();
            // edit-mode Update only ticks on a repaint; this makes the swap show without touching the scene view
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
