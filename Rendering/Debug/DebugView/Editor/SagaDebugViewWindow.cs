using UnityEditor;
using UnityEngine;

namespace Saga.Rendering.Editor
{
    // dockable control for the debug views in any scene; shows in the Saga toolbar dropdown through the Saga/ menu
    public class SagaDebugViewWindow : EditorWindow
    {
        [MenuItem("Saga/Debug Views", false, 100)]
        static void Open()
        {
            var window = GetWindow<SagaDebugViewWindow>();
            window.titleContent = new GUIContent("Saga Debug Views");
            window.Show();
        }

        void OnEnable() => SagaDebugViewSettings.Changed += Repaint;
        void OnDisable() => SagaDebugViewSettings.Changed -= Repaint;

        void OnGUI()
        {
            EditorGUILayout.Space();
            SagaDebugViewSettings.DrawControls();
        }
    }
}
