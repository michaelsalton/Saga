using Saga.World;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEngine;

namespace Saga.World.Editor
{
    // drag in the Scene view to brush a paint slot over the height bands; hold Ctrl (Cmd on macOS) to erase back to the bands
    [EditorTool("Paint Terrain", typeof(SagaTerrain))]
    public class SagaTerrainPaintTool : EditorTool
    {
        // static so the overlay can edit them and the brush survives reselecting the terrain
        internal static int Slot;
        internal static float Radius = 4f;
        internal static float Strength = 0.5f;
        internal static float Hardness = 0.5f;

        // the last point a dab landed on, so dabs are spaced by distance dragged rather than by how many mouse events arrive
        static Vector3 lastDab;
        // paint as it was when the stroke began, so the stroke's undo record can hold just the rectangle it touched
        static byte[] strokeStart;
        static RectInt strokeArea;
        static bool strokeTouched;
        // dithering instead of rounding: a faint brush edge raises a byte by less than half a step per dab, and rounding would leave it stuck forever
        static readonly System.Random Dither = new System.Random();
        static readonly Vector3[] RingPoints = new Vector3[65];

        public override GUIContent toolbarIcon => new GUIContent("Paint", "Paint Terrain: brush the paint slots over the height bands");

        public override void OnToolGUI(EditorWindow window)
        {
            var terrain = target as SagaTerrain;
            // Contains is false until the terrain has been built, and the brush aims with the built heights
            if (!(window is SceneView) || terrain == null || terrain.Data == null || !terrain.Contains(terrain.transform.position))
                return;

            Event current = Event.current;
            // taking the default control means a click paints instead of selecting whatever object is under the cursor
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (current.type == EventType.Layout)
                HandleUtility.AddDefaultControl(controlId);

            bool erase = EditorGUI.actionKey;
            bool overTerrain = TryRaycast(terrain, HandleUtility.GUIPointToWorldRay(current.mousePosition), out Vector3 hit);

            switch (current.type)
            {
                // Alt-drag orbits the camera, so it never starts a stroke
                case EventType.MouseDown when current.button == 0 && !current.alt && overTerrain:
                    GUIUtility.hotControl = controlId;
                    BeginStroke(terrain.Data);
                    Dab(terrain, hit, erase);
                    lastDab = hit;
                    terrain.Data.NotifyPaintChanged();
                    current.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == controlId:
                    if (overTerrain && DabAlong(terrain, hit, erase))
                        terrain.Data.NotifyPaintChanged();
                    window.Repaint();
                    current.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == controlId:
                    GUIUtility.hotControl = 0;
                    EndStroke(terrain.Data);
                    current.Use();
                    break;
                case EventType.MouseMove:
                    window.Repaint();
                    break;
                case EventType.Repaint when overTerrain:
                    DrawBrush(terrain, hit, erase);
                    break;
            }
        }

        // steps along the ray against the terrain's own height queries, so the brush aims correctly with colliders turned off
        static bool TryRaycast(SagaTerrain terrain, Ray ray, out Vector3 hit)
        {
            hit = default;
            float spacing = terrain.Data.Spacing;
            Vector3 previous = ray.origin;
            float previousAbove = previous.y - terrain.SampleHeight(previous);
            // a camera under the ground would hit the underside
            if (previousAbove <= 0f)
                return false;

            float travelled = 0f;
            const float MaxDistance = 20000f;
            while (travelled < MaxDistance)
            {
                // high above the ground big steps are safe; close to it they shrink to half a sample so a thin ridge isn't stepped over
                travelled += Mathf.Max(previousAbove * 0.5f, spacing * 0.5f);
                Vector3 point = ray.GetPoint(travelled);
                float above = point.y - terrain.SampleHeight(point);
                if (above <= 0f)
                {
                    // the ray crossed the ground between the last two points; interpolating the heights above it places the hit instead of snapping to a step
                    float fraction = previousAbove / (previousAbove - above);
                    hit = Vector3.Lerp(previous, point, fraction);
                    // outside the square SampleHeight repeats the edge height, which would let the brush land on ground that isn't there
                    return terrain.Contains(hit);
                }
                previous = point;
                previousAbove = above;
            }
            return false;
        }

        static void BeginStroke(SagaTerrainData data)
        {
            byte[] samples = data.PaintSamples;
            if (strokeStart == null || strokeStart.Length != samples.Length)
                strokeStart = new byte[samples.Length];
            System.Buffer.BlockCopy(samples, 0, strokeStart, 0, samples.Length);
            strokeTouched = false;
        }

        // dabs every quarter radius along the drag, so a fast and a slow drag lay down the same amount of paint
        static bool DabAlong(SagaTerrain terrain, Vector3 hit, bool erase)
        {
            float step = Mathf.Max(Radius * 0.25f, terrain.Data.Spacing);
            Vector3 drag = hit - lastDab;
            float dragDistance = new Vector2(drag.x, drag.z).magnitude;
            int dabs = Mathf.FloorToInt(dragDistance / step);
            for (int i = 1; i <= dabs; i++)
                Dab(terrain, lastDab + drag * (i * step / dragDistance), erase);
            if (dabs > 0)
                lastDab += drag * (dabs * step / dragDistance);
            return dabs > 0;
        }

        // pulls the chosen slot toward full and the other toward none, so painting slot 1 over slot 2 shows slot 1; erasing pulls both toward none, back to the bands
        static void Dab(SagaTerrain terrain, Vector3 worldCenter, bool erase)
        {
            SagaTerrainData data = terrain.Data;
            byte[] samples = data.PaintSamples;
            int resolution = data.Resolution;
            int slots = SagaTerrainData.PaintSlotCount;
            Vector2 center = terrain.WorldToTerrain(worldCenter) / data.Spacing;
            float radiusInSamples = Mathf.Max(Radius / data.Spacing, 0.5f);

            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - radiusInSamples));
            int maxX = Mathf.Min(resolution - 1, Mathf.CeilToInt(center.x + radiusInSamples));
            int minZ = Mathf.Max(0, Mathf.FloorToInt(center.y - radiusInSamples));
            int maxZ = Mathf.Min(resolution - 1, Mathf.CeilToInt(center.y + radiusInSamples));
            if (minX > maxX || minZ > maxZ)
                return;

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, z), center) / radiusInSamples;
                    if (distance >= 1f)
                        continue;
                    // full strength inside the hard core, easing to nothing at the rim
                    float edge = Mathf.Clamp01((distance - Hardness) / Mathf.Max(1f - Hardness, 1e-4f));
                    float amount = Strength * (1f - edge * edge * (3f - 2f * edge));
                    if (amount <= 0f)
                        continue;

                    int index = (z * resolution + x) * slots;
                    for (int slot = 0; slot < slots; slot++)
                    {
                        float value = samples[index + slot] / 255f;
                        float goal = !erase && slot == Slot ? 1f : 0f;
                        value += (goal - value) * amount;
                        samples[index + slot] = (byte)Mathf.Clamp(Mathf.FloorToInt(value * 255f + (float)Dither.NextDouble()), 0, 255);
                    }
                }
            }

            var dabArea = new RectInt(minX, minZ, maxX - minX + 1, maxZ - minZ + 1);
            strokeArea = strokeTouched ? Union(strokeArea, dabArea) : dabArea;
            strokeTouched = true;
        }

        static RectInt Union(RectInt first, RectInt second)
        {
            int minX = Mathf.Min(first.xMin, second.xMin);
            int minY = Mathf.Min(first.yMin, second.yMin);
            return new RectInt(minX, minY, Mathf.Max(first.xMax, second.xMax) - minX, Mathf.Max(first.yMax, second.yMax) - minY);
        }

        static void EndStroke(SagaTerrainData data)
        {
            if (!strokeTouched)
                return;
            SagaTerrainPaintHistory.Record(data, strokeArea, strokeStart);
            Save(data);
        }

        // written after every stroke and undo, so the paint on disk never lags what's drawn
        internal static void Save(SagaTerrainData data)
        {
            TextAsset layer = SagaTerrainDataEditor.WriteLayer(data, "Paint", data.PaintSamples);
            if (data.PaintLayer == layer)
                return;
            data.PaintLayer = layer;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
        }

        static void DrawBrush(SagaTerrain terrain, Vector3 center, bool erase)
        {
            Color ringColor = erase ? new Color(1f, 0.45f, 0.35f) : Color.white;
            Handles.color = ringColor;
            DrawRing(terrain, center, Radius);
            // the inner ring marks where full strength ends and the falloff begins
            if (Hardness > 0.01f && Hardness < 0.99f)
            {
                Handles.color = new Color(ringColor.r, ringColor.g, ringColor.b, 0.4f);
                DrawRing(terrain, center, Radius * Hardness);
            }
        }

        // a circle draped over the ground, so it doesn't vanish into slopes or float over dips
        static void DrawRing(SagaTerrain terrain, Vector3 center, float radius)
        {
            for (int i = 0; i < RingPoints.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / (RingPoints.Length - 1);
                Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                // lifted a few centimetres so the line isn't z-fighting with the ground it lies on
                point.y = terrain.SampleHeight(point) + 0.05f;
                RingPoints[i] = point;
            }
            Handles.DrawAAPolyLine(2f, RingPoints);
        }
    }

    // the brush settings, shown in the Scene view only while the paint tool is active
    [Overlay(typeof(SceneView), "Saga Terrain Paint")]
    class SagaTerrainPaintOverlay : IMGUIOverlay, ITransientOverlay
    {
        public bool visible => ToolManager.activeToolType == typeof(SagaTerrainPaintTool);

        public override void OnGUI()
        {
            var terrain = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<SagaTerrain>() : null;
            var slotLabels = new string[SagaTerrainData.PaintSlotCount];
            for (int slot = 0; slot < slotLabels.Length; slot++)
            {
                Material paintMaterial = terrain != null ? terrain.PaintMaterials[slot] : null;
                slotLabels[slot] = paintMaterial != null ? paintMaterial.name : $"Slot {slot + 1}";
            }

            float previousLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 70f;
            SagaTerrainPaintTool.Slot = GUILayout.Toolbar(SagaTerrainPaintTool.Slot, slotLabels);
            SagaTerrainPaintTool.Radius = EditorGUILayout.Slider("Radius (m)", SagaTerrainPaintTool.Radius, 0.25f, 50f);
            SagaTerrainPaintTool.Strength = EditorGUILayout.Slider("Strength", SagaTerrainPaintTool.Strength, 0.01f, 1f);
            SagaTerrainPaintTool.Hardness = EditorGUILayout.Slider("Hardness", SagaTerrainPaintTool.Hardness, 0f, 1f);
            EditorGUIUtility.labelWidth = previousLabelWidth;

            if (terrain != null && !terrain.PaintSlotInUse(SagaTerrainPaintTool.Slot))
                EditorGUILayout.HelpBox("This slot has no Saga/Standard material, so its paint won't show.", MessageType.Warning);
            EditorGUILayout.LabelField("Drag to paint. Hold Ctrl to erase back to the height bands.", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
