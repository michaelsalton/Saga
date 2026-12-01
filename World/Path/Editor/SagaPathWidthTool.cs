using Saga.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Splines;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.Splines.Interpolators;

namespace Saga.World.Editor
{
    // click the spline to add a width point, drag a point along the path to move it, drag its side handle to set the width there, right-click a point to delete it
    [EditorTool("Path Width", typeof(SagaPath))]
    public class SagaPathWidthTool : EditorTool
    {
        // outline samples per spline; enough to show the shape between points without costing a repaint
        const int OutlineSamples = 96;
        static readonly Vector3[] LeftEdge = new Vector3[OutlineSamples];
        static readonly Vector3[] RightEdge = new Vector3[OutlineSamples];

        public override GUIContent toolbarIcon => new GUIContent("Width", "Path Width: click the spline to add a width point, drag a point along it to move it, drag its side handle to set the width, right-click a point to delete it");

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView) || !(target is SagaPath path) || path.Container == null)
                return;

            SplineContainer container = path.Container;
            float baseHalfWidth = path.CurrentProfile.pathWidth * 0.5f;
            Event current = Event.current;
            // only mouse events edit; recording on every repaint would snapshot the container many times a frame
            if (current.type == EventType.MouseDown || current.type == EventType.MouseDrag)
                Undo.RecordObject(container, "Edit Path Width");

            for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
            {
                Spline spline = container.Splines[splineIndex];
                SplineData<float> widths = SagaPath.GetOrCreateWidthData(spline);

                // the package's handles work in the spline's own space, so they're drawn through the container's transform
                using (new Handles.DrawingScope(container.transform.localToWorldMatrix))
                    spline.DataPointHandles(widths, false, splineIndex);

                DrawOutline(container, splineIndex, widths, baseHalfWidth);

                for (int i = 0; i < widths.Count; i++)
                {
                    DataPoint<float> point = widths[i];
                    float splineT = spline.ConvertIndexUnit(point.Index, widths.PathIndexUnit, PathIndexUnit.Normalized);
                    Frame(container, splineIndex, splineT, out Vector3 centre, out Vector3 right);

                    Vector3 edge = centre + right * (baseHalfWidth * point.Value);
                    float handleSize = HandleUtility.GetHandleSize(edge) * 0.08f;
                    Handles.color = Color.yellow;
                    Handles.DrawLine(centre, edge);
                    EditorGUI.BeginChangeCheck();
                    Vector3 moved = Handles.Slider(edge, right, handleSize, Handles.DotHandleCap, 0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        // how far out the handle sits, as a multiple of the path's own half-width
                        float value = Mathf.Max(0.05f, Vector3.Dot(moved - centre, right) / baseHalfWidth);
                        widths[i] = new DataPoint<float>(point.Index, value);
                    }
                    Handles.Label(edge, $" x{point.Value:0.##}");
                }
            }
        }

        // the dirt's edges as the width points shape them, before taper, bends and slope; a guide while placing points
        static void DrawOutline(SplineContainer container, int splineIndex, SplineData<float> widths, float baseHalfWidth)
        {
            if (!SagaPathEditor.ShowPreview || Event.current.type != EventType.Repaint)
                return;
            Spline spline = container.Splines[splineIndex];
            for (int i = 0; i < OutlineSamples; i++)
            {
                float splineT = i / (float)(OutlineSamples - 1);
                Frame(container, splineIndex, splineT, out Vector3 centre, out Vector3 right);
                float scale = widths.Count > 0 ? widths.Evaluate(spline, splineT, PathIndexUnit.Normalized, new LerpFloat()) : 1f;
                LeftEdge[i] = centre - right * (baseHalfWidth * scale);
                RightEdge[i] = centre + right * (baseHalfWidth * scale);
            }
            Handles.color = new Color(1f, 0.85f, 0.3f, 0.8f);
            Handles.DrawPolyLine(LeftEdge);
            Handles.DrawPolyLine(RightEdge);
        }

        // world centre and flattened right vector at a point on the spline, matching how Build reads it
        static void Frame(SplineContainer container, int splineIndex, float splineT, out Vector3 centre, out Vector3 right)
        {
            container.Evaluate(splineIndex, splineT, out float3 position, out float3 tangent, out float3 _);
            centre = position;
            Vector3 forward = Vector3.ProjectOnPlane(tangent, Vector3.up);
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, forward);
        }
    }
}
