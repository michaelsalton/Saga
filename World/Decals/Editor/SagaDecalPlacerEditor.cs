using UnityEditor;
using UnityEngine;

namespace Saga.World.Editor
{
    // a bake over a whole map can take seconds, so it runs on a button rather than on every inspector change the way the scatters rebuild
    [CustomEditor(typeof(SagaDecalPlacer))]
    class SagaDecalPlacerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var placer = (SagaDecalPlacer)target;

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(placer.RuleCount == 0))
                {
                    if (GUILayout.Button("Bake"))
                    {
                        int placed = placer.Bake();
                        Debug.Log($"[SagaDecalPlacer] Baked {placed} decal(s) under {placer.name}.");
                    }
                }
                if (GUILayout.Button("Clear")) placer.Clear();
            }
            EditorGUILayout.HelpBox("Bake replaces every child of this GameObject and can't be undone. Hand-placed decals belong elsewhere; to keep a baked one, drag it out of this hierarchy.", MessageType.None);
        }
    }
}
