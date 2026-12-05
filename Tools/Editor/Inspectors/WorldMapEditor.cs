using System.IO;
using Saga.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Tools.Editor
{
    // the World Map's image as a top-down render of the open scenes, so a game can start from a real layout and paint over it later
    [CustomEditor(typeof(WorldMap))]
    class WorldMapEditor : UnityEditor.Editor
    {
        static readonly int[] Resolutions = { 1024, 2048, 4096, 8192 };
        static readonly string[] ResolutionNames = { "1024 (longer side)", "2048 (longer side)", "4096 (longer side)", "8192 (longer side)" };
        const string ResolutionPref = "Saga.WorldMap.CaptureResolution";
        // the camera sits just above the tallest thing in the area: close enough that distance fog barely touches the ground
        const float CameraClearance = 5f;
        // outside the scene's geometry: a dark ground rather than whatever the sky would draw
        static readonly Color Background = new(0.08f, 0.08f, 0.08f, 1f);

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("From the Scene", EditorStyles.boldLabel);

            if (GUILayout.Button(new GUIContent("Fit Area To Scene", "Set World Min and Max to the open scenes' terrains, or to all their renderers when there's no terrain.")))
                FitArea();

            int resolution = EditorPrefs.GetInt(ResolutionPref, 2048);
            int picked = EditorGUILayout.IntPopup("Capture Size", resolution, ResolutionNames, Resolutions);
            if (picked != resolution) EditorPrefs.SetInt(ResolutionPref, picked);

            if (GUILayout.Button(new GUIContent("Capture From Scene", "Render the map's area straight down from above, save it as a PNG next to this asset, and use it as the image.")))
                Capture(picked);

            EditorGUILayout.HelpBox("Captures what the open scenes look like now, lit as they are. Set the time of day you want first, and repaint the PNG freely afterwards: capturing again overwrites it.", MessageType.None);
        }

        void FitArea()
        {
            if (!TrySceneBounds(out var bounds))
            {
                EditorUtility.DisplayDialog("Fit Area To Scene", "The open scenes have no terrains or renderers to fit to.", "OK");
                return;
            }
            serializedObject.Update();
            serializedObject.FindProperty("worldMin").vector2Value = new Vector2(bounds.min.x, bounds.min.z);
            serializedObject.FindProperty("worldMax").vector2Value = new Vector2(bounds.max.x, bounds.max.z);
            serializedObject.ApplyModifiedProperties();
        }

        // terrains when there are any: renderers include far-off backdrops like the horizon ring that no one wants on the map
        static bool TrySceneBounds(out Bounds bounds)
        {
            bounds = default;
            bool found = false;
            foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (terrain.terrainData == null) continue;
                var terrainBounds = new Bounds(terrain.transform.position + terrain.terrainData.size * 0.5f, terrain.terrainData.size);
                if (found) bounds.Encapsulate(terrainBounds);
                else bounds = terrainBounds;
                found = true;
            }
            if (found) return true;

            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (renderer is ParticleSystemRenderer or TrailRenderer or LineRenderer) continue;
                if (found) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                found = true;
            }
            return found;
        }

        void Capture(int longSide)
        {
            var map = (WorldMap)target;
            serializedObject.Update();
            Vector2 min = serializedObject.FindProperty("worldMin").vector2Value;
            Vector2 max = serializedObject.FindProperty("worldMax").vector2Value;
            Vector2 size = max - min;
            if (size.x <= 0f || size.y <= 0f) return;

            if (!HeightRange(min, max, out float bottom, out float top))
            {
                EditorUtility.DisplayDialog("Capture From Scene", "Nothing in the open scenes lies inside the map's area. Set World Min and Max, or use Fit Area To Scene.", "OK");
                return;
            }

            // the image takes the area's proportions, so a metre is the same number of pixels across and down
            float aspect = size.x / size.y;
            int width = aspect >= 1f ? longSide : Mathf.Max(1, Mathf.RoundToInt(longSide * aspect));
            int height = aspect >= 1f ? Mathf.Max(1, Mathf.RoundToInt(longSide / aspect)) : longSide;

            string assetPath = AssetDatabase.GetAssetPath(map);
            string imagePath = Path.ChangeExtension(assetPath, null) + ".png";

            var cameraObject = new GameObject("World Map Capture") { hideFlags = HideFlags.HideAndDontSave };
            var renderTarget = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D readback = null;
            try
            {
                EditorUtility.DisplayProgressBar("Capture From Scene", "Rendering the map…", 0.3f);
                renderTarget.Create();
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = size.y * 0.5f;
                camera.aspect = aspect;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Background;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = top - bottom + CameraClearance + 1f;
                // looking straight down with +Z at the top of the picture, the way WorldMap reads its image
                cameraObject.transform.SetPositionAndRotation(
                    new Vector3(min.x + size.x * 0.5f, top + CameraClearance, min.y + size.y * 0.5f),
                    Quaternion.Euler(90f, 0f, 0f));

                Render(camera, renderTarget);
                readback = Readback(renderTarget, width, height);

                EditorUtility.DisplayProgressBar("Capture From Scene", "Saving the image…", 0.7f);
                File.WriteAllBytes(imagePath, readback.EncodeToPNG());
                AssetDatabase.ImportAsset(imagePath, ImportAssetOptions.ForceUpdate);
                ConfigureImport(imagePath, Mathf.Max(width, height));

                serializedObject.Update();
                serializedObject.FindProperty("image").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
                serializedObject.ApplyModifiedProperties();
                Debug.Log($"[WorldMap] Captured {width}x{height} to {imagePath}.", map);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (readback != null) Object.DestroyImmediate(readback);
                renderTarget.Release();
                Object.DestroyImmediate(renderTarget);
                Object.DestroyImmediate(cameraObject);
            }
        }

        // how tall the area's contents are, so the camera clears the highest roof and still reaches the lowest ground
        static bool HeightRange(Vector2 min, Vector2 max, out float bottom, out float top)
        {
            bottom = float.MaxValue;
            top = float.MinValue;
            var area = new Rect(min, max - min);
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var bounds = renderer.bounds;
                var footprint = new Rect(bounds.min.x, bounds.min.z, bounds.size.x, bounds.size.z);
                if (!area.Overlaps(footprint)) continue;
                bottom = Mathf.Min(bottom, bounds.min.y);
                top = Mathf.Max(top, bounds.max.y);
            }
            foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (terrain.terrainData == null) continue;
                bottom = Mathf.Min(bottom, terrain.transform.position.y);
                top = Mathf.Max(top, terrain.transform.position.y + terrain.terrainData.size.y);
            }
            return top >= bottom;
        }

        // the same route as the furnace measurer: a render request leaves the camera's own target alone, and older pipelines fall back to Render
        static void Render(Camera camera, RenderTexture target)
        {
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
                return;
            }
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
        }

        static Texture2D Readback(RenderTexture target, int width, int height)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var readback = new Texture2D(width, height, TextureFormat.RGB24, false);
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readback.Apply(false);
            RenderTexture.active = previous;
            return readback;
        }

        // a UI picture shown whole and zoomed: full size, mipmapped for the zoomed-out view, clamped so the edges don't bleed
        static void ConfigureImport(string imagePath, int longSide)
        {
            if (AssetImporter.GetAtPath(imagePath) is not TextureImporter importer) return;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = Mathf.Max(longSide, 2048);
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }
}
