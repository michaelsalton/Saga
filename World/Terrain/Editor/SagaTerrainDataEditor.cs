using System;
using System.IO;
using System.Linq;
using Saga.World;
using UnityEditor;
using UnityEngine;

namespace Saga.World.Editor
{
    [CustomEditor(typeof(SagaTerrainData))]
    public class SagaTerrainDataEditor : UnityEditor.Editor
    {
        static readonly string[] ResolutionLabels = SagaTerrainData.SupportedResolutions.Select(value => $"{value} x {value}").ToArray();

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var data = (SagaTerrainData)target;

            // composing raises Changed, which rebuilds every terrain using this asset
            using (new EditorGUI.DisabledScope(!data.NeedsBuild))
            {
                if (GUILayout.Button("Build"))
                    data.NotifyChanged();
            }

            EditorGUILayout.Space();
            DrawResolution(data);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Base Layer", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Imports a square 16-bit .r16/.raw heightmap, resampled to the resolution above. Export it from Gaea or World Machine with 0 = -50 m and 65535 = 150 m, or the heights will be scaled.", MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Import Heightmap..."))
                    ImportHeightmap(data);
                using (new EditorGUI.DisabledScope(data.BaseLayer == null))
                {
                    if (GUILayout.Button("Clear"))
                        ClearBaseLayer(data);
                }
            }
        }

        static void DrawResolution(SagaTerrainData data)
        {
            int current = Array.IndexOf(SagaTerrainData.SupportedResolutions, data.Resolution);
            int chosen = EditorGUILayout.Popup(new GUIContent("Resolution", "Height samples per side. Changing it resamples both layers on disk."), current, ResolutionLabels);
            EditorGUILayout.LabelField(" ", $"{data.Spacing:0.###} m between samples", EditorStyles.miniLabel);
            if (chosen == current || chosen < 0)
                return;

            int newResolution = SagaTerrainData.SupportedResolutions[chosen];
            bool hasLayers = data.BaseLayer != null || data.SculptLayer != null;
            // lowering the resolution averages detail away for good, and the files are rewritten outside Unity's undo
            if (hasLayers && !EditorUtility.DisplayDialog("Change Terrain Resolution",
                    $"Resample {data.name}'s layers from {data.Resolution}² to {newResolution}²? This rewrites the .bytes files and can't be undone. Going down loses detail permanently.",
                    "Resample", "Cancel"))
                return;

            ChangeResolution(data, newResolution);
        }

        static void ChangeResolution(SagaTerrainData data, int newResolution)
        {
            int oldResolution = data.Resolution;

            if (data.BaseLayer != null)
            {
                ushort[] samples = data.BaseLayer.GetData<ushort>().ToArray();
                if (samples.Length == oldResolution * oldResolution)
                    data.BaseLayer = WriteLayer(data, "Base", ToBytes(ResampleUnsigned(samples, oldResolution, newResolution)));
                else
                    Debug.LogError($"{data.name}: base layer doesn't match {oldResolution}²; left as is.", data);
            }

            if (data.SculptLayer != null)
            {
                float[] samples = data.SculptLayer.GetData<float>().ToArray();
                if (samples.Length == oldResolution * oldResolution)
                    data.SculptLayer = WriteLayer(data, "Sculpt", ToBytes(Resample(samples, oldResolution, newResolution)));
                else
                    Debug.LogError($"{data.name}: sculpt layer doesn't match {oldResolution}²; left as is.", data);
            }

            if (data.PaintLayer != null)
            {
                byte[] samples = data.PaintLayer.GetData<byte>().ToArray();
                if (samples.Length == oldResolution * oldResolution * SagaTerrainData.PaintSlotCount)
                    data.PaintLayer = WriteLayer(data, "Paint", ResamplePaint(samples, oldResolution, newResolution));
                else
                    Debug.LogError($"{data.name}: paint layer doesn't match {oldResolution}²; left as is.", data);
            }

            data.SetResolution(newResolution);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            data.NotifyChanged();
        }

        static void ImportHeightmap(SagaTerrainData data)
        {
            string sourcePath = EditorUtility.OpenFilePanel("Import Heightmap", "", "r16,raw");
            if (string.IsNullOrEmpty(sourcePath))
                return;

            byte[] sourceBytes = File.ReadAllBytes(sourcePath);
            int sourceResolution = Mathf.RoundToInt(Mathf.Sqrt(sourceBytes.Length / 2f));
            if (sourceResolution * sourceResolution * 2 != sourceBytes.Length)
            {
                Debug.LogError($"{Path.GetFileName(sourcePath)} is {sourceBytes.Length} bytes, which isn't a square grid of 16-bit samples.");
                return;
            }

            // the editor only runs on little-endian CPUs, so a raw block copy reads .r16 correctly
            var sourceSamples = new ushort[sourceResolution * sourceResolution];
            Buffer.BlockCopy(sourceBytes, 0, sourceSamples, 0, sourceBytes.Length);

            int resolution = data.Resolution;
            ushort[] samples = sourceResolution == resolution ? sourceSamples : ResampleUnsigned(sourceSamples, sourceResolution, resolution);

            TextAsset layer = WriteLayer(data, "Base", ToBytes(samples));
            Undo.RecordObject(data, "Import Terrain Heightmap");
            data.BaseLayer = layer;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            data.NotifyChanged();

            if (sourceResolution != resolution)
                Debug.Log($"{data.name}: resampled {Path.GetFileName(sourcePath)} from {sourceResolution}² to {resolution}².", data);
        }

        static void ClearBaseLayer(SagaTerrainData data)
        {
            Undo.RecordObject(data, "Clear Terrain Base Layer");
            data.BaseLayer = null;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            data.NotifyChanged();
        }

        static ushort[] ResampleUnsigned(ushort[] source, int sourceResolution, int targetResolution)
        {
            float[] widened = Array.ConvertAll(source, sample => (float)sample);
            float[] resampled = Resample(widened, sourceResolution, targetResolution);
            return Array.ConvertAll(resampled, sample => (ushort)Mathf.Clamp(Mathf.RoundToInt(sample), 0, 65535));
        }

        // the slots are interleaved, so each is pulled out, resampled on its own and woven back
        static byte[] ResamplePaint(byte[] source, int sourceResolution, int targetResolution)
        {
            int slots = SagaTerrainData.PaintSlotCount;
            var target = new byte[targetResolution * targetResolution * slots];
            var channel = new float[sourceResolution * sourceResolution];
            for (int slot = 0; slot < slots; slot++)
            {
                for (int i = 0; i < channel.Length; i++)
                    channel[i] = source[i * slots + slot];
                float[] resampled = Resample(channel, sourceResolution, targetResolution);
                for (int i = 0; i < resampled.Length; i++)
                    target[i * slots + slot] = (byte)Mathf.Clamp(Mathf.RoundToInt(resampled[i]), 0, 255);
            }
            return target;
        }

        // bilinear, mapping corner to corner so both grids keep a sample on each edge
        static float[] Resample(float[] source, int sourceResolution, int targetResolution)
        {
            var target = new float[targetResolution * targetResolution];
            float scale = (sourceResolution - 1f) / (targetResolution - 1f);
            for (int z = 0; z < targetResolution; z++)
            {
                float sourceZ = z * scale;
                int cornerZ = Mathf.Min((int)sourceZ, sourceResolution - 2);
                float fractionZ = sourceZ - cornerZ;
                for (int x = 0; x < targetResolution; x++)
                {
                    float sourceX = x * scale;
                    int cornerX = Mathf.Min((int)sourceX, sourceResolution - 2);
                    float fractionX = sourceX - cornerX;

                    int nearRow = cornerZ * sourceResolution + cornerX;
                    int farRow = nearRow + sourceResolution;
                    float near = Mathf.Lerp(source[nearRow], source[nearRow + 1], fractionX);
                    float far = Mathf.Lerp(source[farRow], source[farRow + 1], fractionX);
                    target[z * targetResolution + x] = Mathf.Lerp(near, far, fractionZ);
                }
            }
            return target;
        }

        static byte[] ToBytes(Array samples)
        {
            var bytes = new byte[Buffer.ByteLength(samples)];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        // layers live beside the data asset as <AssetName>_<Layer>.bytes, which Unity imports as a TextAsset holding the raw bytes
        internal static TextAsset WriteLayer(SagaTerrainData data, string layerName, byte[] bytes)
        {
            string assetPath = AssetDatabase.GetAssetPath(data);
            string layerPath = Path.Combine(Path.GetDirectoryName(assetPath), $"{data.name}_{layerName}.bytes").Replace('\\', '/');
            File.WriteAllBytes(layerPath, bytes);
            AssetDatabase.ImportAsset(layerPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<TextAsset>(layerPath);
        }
    }
}
