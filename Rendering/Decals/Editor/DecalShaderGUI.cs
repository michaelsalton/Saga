using System;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace Saga.Rendering.Editor
{
    public class DecalShaderGUI : ShaderGUI
    {
        // one bit per header; the list stores open/closed state as a mask
        [Flags]
        enum Expandable : uint
        {
            SurfaceOptions = 1 << 0,
            SurfaceInputs = 1 << 1,
            LayerOpacity = 1 << 2,
            Fade = 1 << 3,
        }

        readonly MaterialHeaderScopeList headers = new MaterialHeaderScopeList(uint.MaxValue);
        bool headersRegistered;
        MaterialEditor materialEditor;
        MaterialProperty[] properties;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            // Unity hands over a fresh property array every call, so the draw callbacks read this frame's
            this.materialEditor = materialEditor;
            this.properties = properties;

            if (!headersRegistered)
            {
                headers.RegisterHeaderScope(new GUIContent("Surface Options"), (uint)Expandable.SurfaceOptions, DrawSurfaceOptions);
                headers.RegisterHeaderScope(new GUIContent("Surface Inputs"), (uint)Expandable.SurfaceInputs, DrawSurfaceInputs);
                headers.RegisterHeaderScope(new GUIContent("Fade"), (uint)Expandable.Fade, DrawFade);
                headers.RegisterHeaderScope(new GUIContent("Layer Opacity"), (uint)Expandable.LayerOpacity, DrawLayerOpacity);
                headersRegistered = true;
            }

            headers.DrawHeaders(materialEditor, (Material)materialEditor.target);

            // no render queue field: URP's decal system sorts by Draw Order and never reads the queue
            materialEditor.EnableInstancingField();
        }

        void DrawProperty(string propertyName)
        {
            MaterialProperty property = FindProperty(propertyName, properties);
            materialEditor.ShaderProperty(property, property.displayName);
        }

        void DrawSurfaceOptions(Material material)
        {
            DrawProperty("_DrawOrder");
        }

        // no tiling and offset row, unlike Standard: the projector's UV Scale and UV Offset place the texture, which is what lets one atlas serve many decals
        void DrawSurfaceInputs(Material material)
        {
            materialEditor.TexturePropertySingleLine(new GUIContent("Base Map", "Alpha is the decal's mask."), FindProperty("_BaseMap", properties), FindProperty("_BaseColor", properties));
            materialEditor.TexturePropertySingleLine(new GUIContent("Normal Map"), FindProperty("_NormalMap", properties), FindProperty("_NormalScale", properties));
            materialEditor.TexturePropertySingleLine(new GUIContent("ORM"), FindProperty("_ORMMap", properties));
            DrawProperty("_Roughness");
            DrawProperty("_Metallic");
            DrawProperty("_OcclusionStrength");
        }

        void DrawFade(Material material)
        {
            DrawProperty("_EdgeFade");
            DrawProperty("_FadeReach");
            DrawProperty("_Roundness");
            DrawProperty("_DepthFade");
            DrawProperty("_EdgeNoiseStrength");
            // the size only matters once there's noise to size
            using (new EditorGUI.DisabledScope(FindProperty("_EdgeNoiseStrength", properties).floatValue <= 0f))
            {
                EditorGUI.indentLevel++;
                DrawProperty("_EdgeNoiseScale");
                EditorGUI.indentLevel--;
            }
        }

        void DrawLayerOpacity(Material material)
        {
            DrawProperty("_AlbedoOpacity");
            DrawProperty("_NormalOpacity");
            DrawProperty("_SurfaceOpacity");
        }
    }
}
