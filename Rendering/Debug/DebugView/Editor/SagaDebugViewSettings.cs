using System;
using UnityEditor;
using UnityEngine;

namespace Saga.Rendering.Editor
{
    // the single owner of the debug views in the editor, so the window and the furnace inspector can't overwrite each other
    [InitializeOnLoad]
    public static class SagaDebugViewSettings
    {
        // SessionState: survives scene switches and recompiles, resets on editor restart so a forgotten view doesn't greet you next week
        const string SurfaceViewKey = "Saga.DebugView.Surface";
        const string BufferViewKey = "Saga.DebugView.Buffer";
        const string DepthRangeKey = "Saga.DebugView.DepthRange";
        const float DefaultDepthRange = 32f;

        static readonly GUIContent SurfaceLabel = new("Surface View", "Replaces every Saga/Standard-based surface's output with one property or one lighting term. Drawn before post, so tonemapping still applies unless post is off.");
        static readonly GUIContent BufferLabel = new("Buffer View", "Draws one of the camera's screen-space buffers over the image, after post. Ambient Occlusion needs the SSAO feature on the camera's renderer.");
        static readonly GUIContent DepthRangeLabel = new("Depth Range", "Metres of eye depth shown as white in the Depth buffer view.");

        // lets every open drawer repaint when another one changes the state
        public static event Action Changed;

        static SagaDebugViewSettings()
        {
            // a recompile wipes SagaDebugView's static state, including its camera subscription, so the saved views are pushed back after every reload
            EditorApplication.delayCall += Apply;
        }

        public static SagaSurfaceDebugView SurfaceView
        {
            get => (SagaSurfaceDebugView)SessionState.GetInt(SurfaceViewKey, 0);
            set { SessionState.SetInt(SurfaceViewKey, (int)value); Apply(); }
        }

        public static SagaBufferDebugView BufferView
        {
            get => (SagaBufferDebugView)SessionState.GetInt(BufferViewKey, 0);
            set { SessionState.SetInt(BufferViewKey, (int)value); Apply(); }
        }

        public static float DepthRange
        {
            get => SessionState.GetFloat(DepthRangeKey, DefaultDepthRange);
            set { SessionState.SetFloat(DepthRangeKey, Mathf.Max(0.01f, value)); Apply(); }
        }

        public static void Apply()
        {
            SagaDebugView.Set(SurfaceView, BufferView, DepthRange);
            Changed?.Invoke();
            SceneView.RepaintAll();
            // the game view only redraws on its own when something in the scene changes
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // shared by the window and the furnace inspector so both show the same controls
        public static void DrawControls()
        {
            EditorGUI.BeginChangeCheck();
            var surfaceView = (SagaSurfaceDebugView)EditorGUILayout.EnumPopup(SurfaceLabel, SurfaceView);
            var bufferView = (SagaBufferDebugView)EditorGUILayout.EnumPopup(BufferLabel, BufferView);

            float depthRange = DepthRange;
            using (new EditorGUI.DisabledScope(bufferView != SagaBufferDebugView.Depth))
                depthRange = EditorGUILayout.FloatField(DepthRangeLabel, depthRange);

            if (EditorGUI.EndChangeCheck())
            {
                SessionState.SetInt(SurfaceViewKey, (int)surfaceView);
                SessionState.SetInt(BufferViewKey, (int)bufferView);
                SessionState.SetFloat(DepthRangeKey, Mathf.Max(0.01f, depthRange));
                Apply();
            }

            bool anyActive = surfaceView != SagaSurfaceDebugView.Off || bufferView != SagaBufferDebugView.Off;
            using (new EditorGUI.DisabledScope(!anyActive))
            {
                if (GUILayout.Button("All Off"))
                {
                    SessionState.SetInt(SurfaceViewKey, 0);
                    SessionState.SetInt(BufferViewKey, 0);
                    Apply();
                }
            }
        }
    }
}
