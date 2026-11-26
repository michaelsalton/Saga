using System.Collections.Generic;
using Saga.World;
using UnityEditor;
using UnityEngine;

namespace Saga.World.Editor
{
    [CustomEditor(typeof(SagaTerrain))]
    public class SagaTerrainEditor : UnityEditor.Editor
    {
        static readonly string[] LayerLabels = { "Layer 0 (Lowest)", "Layer 1", "Layer 2", "Layer 3 (Highest)" };

        SerializedProperty data;
        SerializedProperty material;
        SerializedProperty layerMaterials;
        SerializedProperty meshStride;
        SerializedProperty pixelError;
        SerializedProperty generateColliders;
        SerializedProperty coarseLevelLayers;

        void OnEnable()
        {
            data = serializedObject.FindProperty("data");
            material = serializedObject.FindProperty("material");
            layerMaterials = serializedObject.FindProperty("layerMaterials");
            meshStride = serializedObject.FindProperty("meshStride");
            pixelError = serializedObject.FindProperty("pixelError");
            generateColliders = serializedObject.FindProperty("generateColliders");
            coarseLevelLayers = serializedObject.FindProperty("coarseLevelLayers");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.PropertyField(data);
            EditorGUILayout.PropertyField(material, new GUIContent("Terrain Material"));
            if (material.objectReferenceValue is Material terrainMaterial && terrainMaterial.shader.name != "Saga/Terrain")
                EditorGUILayout.HelpBox("The terrain material should use Saga/Terrain; the layer slots are copied into its properties.", MessageType.Warning);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Layer Materials", EditorStyles.boldLabel);
            int layersInUse = ((SagaTerrain)target).LayersInUse;
            EditorGUILayout.LabelField($"{layersInUse} in use: slots count up to the highest one filled. The band each layer occupies is set by the start heights on the terrain material.", EditorStyles.wordWrappedMiniLabel);
            for (int i = 0; i < SagaTerrain.LayerCount && i < layerMaterials.arraySize; i++)
            {
                SerializedProperty layer = layerMaterials.GetArrayElementAtIndex(i);
                EditorGUILayout.PropertyField(layer, new GUIContent(LayerLabels[i]));
                var layerMaterial = layer.objectReferenceValue as Material;
                // a gap below a filled slot still owns a band, and with nothing to copy it draws with the terrain material's own placeholder textures
                if (layerMaterial == null && i < layersInUse)
                    EditorGUILayout.HelpBox("Empty, but this band is in use, so it draws with the terrain material's placeholder textures.", MessageType.Warning);
                DrawLayerWarnings(layerMaterial);
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(meshStride);
            if (data.objectReferenceValue is SagaTerrainData terrainData)
            {
                float vertexSpacing = terrainData.Spacing * meshStride.intValue;
                EditorGUILayout.LabelField(" ", $"{vertexSpacing:0.###} m between vertices at full detail", EditorStyles.miniLabel);
            }
            EditorGUILayout.PropertyField(pixelError);
            EditorGUILayout.PropertyField(generateColliders);
            EditorGUILayout.PropertyField(coarseLevelLayers);

            serializedObject.ApplyModifiedProperties();

            // after applying, so the button sees this frame's edits as pending
            EditorGUILayout.Space();
            foreach (SagaTerrain terrain in targets)
            {
                using (new EditorGUI.DisabledScope(!terrain.NeedsBuild))
                {
                    if (GUILayout.Button(targets.Length > 1 ? $"Build {terrain.name}" : "Build"))
                        terrain.Build();
                }
            }
        }

        static void DrawLayerWarnings(Material layer)
        {
            List<string> features = SagaTerrainLayerCopy.UnsupportedFeatures(layer);
            if (features.Count == 0)
                return;

            bool skipped = layer.shader == null || layer.shader.name != SagaTerrainLayerCopy.StandardShaderName;
            string message = skipped ? $"{layer.name} {features[0]}." : $"Not applied on terrain: {string.Join(", ", features)}.";
            EditorGUILayout.HelpBox(message, skipped ? MessageType.Warning : MessageType.Info);
        }
    }
}
