using System;
using Saga.World;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Saga.World.Editor
{
    // layer textures and surface values arrive from the Layer Materials on SagaTerrain, so this inspector only draws what the terrain material owns
    public class TerrainShaderGUI : ShaderGUI
    {
        // one bit per header; the list stores open/closed state as a mask, and boundary headers use bit N for layer N, which is why bit 0 is unused
        [Flags]
        enum Expandable : uint
        {
            Layer1 = 1 << 1,
            Layer2 = 1 << 2,
            Layer3 = 1 << 3,
            AA = 1 << 4,
            Reflections = 1 << 5,
            Quality = 1 << 6,
            POM = 1 << 7,
            PaintSlot1 = 1 << 8,
            PaintSlot2 = 1 << 9,
        }

        MaterialHeaderScopeList headers;
        int registeredLayers = -1;
        MaterialEditor materialEditor;
        MaterialProperty[] properties;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            // Unity hands over a fresh property array every call, so the draw callbacks read this frame's
            this.materialEditor = materialEditor;
            this.properties = properties;

            var material = (Material)materialEditor.target;
            int layers = LayersInUse(material, out string source);

            // a header list can't drop entries once registered, so it's rebuilt whenever the layer count moves
            if (layers != registeredLayers)
            {
                headers = new MaterialHeaderScopeList(uint.MaxValue);
                // layer 0 fills everything below layer 1 and owns no boundary, so it has nothing to set here
                for (int index = 1; index < layers; index++)
                {
                    int boundary = index;
                    headers.RegisterHeaderScope(new GUIContent($"Layer {boundary}"), 1u << boundary, unused => DrawBoundary(boundary));
                }
                headers.RegisterHeaderScope(new GUIContent("Paint Slot 1", "How slot 1 meets whatever it's painted over."), (uint)Expandable.PaintSlot1, unused => DrawPaintSlot(SagaTerrain.FirstPaintLayer));
                headers.RegisterHeaderScope(new GUIContent("Paint Slot 2", "How slot 2 meets whatever it's painted over."), (uint)Expandable.PaintSlot2, unused => DrawPaintSlot(SagaTerrain.FirstPaintLayer + 1));
                headers.RegisterHeaderScope(new GUIContent("Parallax Occlusion Mapping", "How far out the relief reaches. Depth, remap and step counts come from each layer material."), (uint)Expandable.POM, DrawPOM);
                headers.RegisterHeaderScope(new GUIContent("Anti-Aliasing"), (uint)Expandable.AA, DrawAA);
                headers.RegisterHeaderScope(new GUIContent("Reflections"), (uint)Expandable.Reflections, DrawReflections);
                headers.RegisterHeaderScope(new GUIContent("Quality Settings"), (uint)Expandable.Quality, DrawQuality);
                registeredLayers = layers;
            }

            EditorGUILayout.HelpBox($"Layer and paint slot textures come from the Layer Materials and Paint Materials on the Saga Terrain component. {source}", MessageType.None);
            headers.DrawHeaders(materialEditor, material);
        }

        // the count lives on SagaTerrain, which the material can't see, so the open scenes are searched for terrains drawing with it; with none found every boundary stays editable
        static int LayersInUse(Material material, out string source)
        {
            int layers = 0;
            string terrainName = null;
            foreach (SagaTerrain terrain in Object.FindObjectsByType<SagaTerrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (terrain.TerrainMaterial != material)
                    continue;
                // a material shared by several terrains shows the boundaries the busiest one needs
                if (terrain.LayersInUse > layers)
                {
                    layers = terrain.LayersInUse;
                    terrainName = terrain.name;
                }
            }

            if (layers == 0)
            {
                source = "No terrain in the open scenes uses this material, so every layer is shown.";
                return SagaTerrain.LayerCount;
            }
            source = $"Showing the {layers} layer{(layers == 1 ? "" : "s")} filled on {terrainName}.";
            return layers;
        }

        void DrawProperty(string propertyName, string label = null)
        {
            MaterialProperty property = FindProperty(propertyName, properties);
            materialEditor.ShaderProperty(property, label ?? property.displayName);
        }

        // everything here shapes only where this layer meets the one below it
        void DrawBoundary(int index)
        {
            string prefix = $"_Layer{index}";

            DrawProperty(prefix + "StartHeight");
            // a start below the previous layer's makes this layer cover that one entirely, so it would never show
            if (index > 1 && FindProperty(prefix + "StartHeight", properties).floatValue < FindProperty($"_Layer{index - 1}StartHeight", properties).floatValue)
                EditorGUILayout.HelpBox($"Starts below Layer {index - 1}, which hides Layer {index - 1} completely.", MessageType.Warning);

            DrawProperty(prefix + "TransitionWidth");
            DrawProperty(prefix + "EdgeNoise");
            DrawProperty(prefix + "EdgeNoiseScale");
            DrawProperty(prefix + "HeightBlendStrength");
            DrawProperty(prefix + "HeightBlendDepth");
        }

        // a paint slot has no band, so where it lies comes from the brush and only its edge against the ground beneath is set here
        void DrawPaintSlot(int layerIndex)
        {
            DrawProperty($"_Layer{layerIndex}HeightBlendStrength");
            DrawProperty($"_Layer{layerIndex}HeightBlendDepth");
            DrawProperty($"_Layer{layerIndex}PaintNoise");
            DrawProperty($"_Layer{layerIndex}PaintNoiseScale");
        }

        void DrawPOM(Material material)
        {
            DrawProperty("_POMFadeEnd");
            EditorGUILayout.LabelField(" ", "Full relief up to 75% of this distance, gone by 100%.", EditorStyles.miniLabel);
        }

        void DrawAA(Material material)
        {
            DrawProperty("_SpecularAA");
        }

        void DrawReflections(Material material)
        {
            DrawProperty("_EnvironmentReflections");
        }

        void DrawQuality(Material material)
        {
            DrawProperty("_MultiScatter");
            DrawProperty("_EnergyBalance");
            DrawProperty("_SpecularOcclusion");
        }
    }
}
