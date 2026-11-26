using System;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace Saga.World.Editor
{
    public class WaterShaderGUI : ShaderGUI
    {
        // one bit per header; the list stores open/closed state as a mask
        [Flags]
        enum Expandable : uint
        {
            Surface = 1 << 0,
            Underwater = 1 << 1,
            Ripples = 1 << 2,
            Reflections = 1 << 3,
            Foam = 1 << 4,
            Shoreline = 1 << 5,
            Quality = 1 << 6,
            Waves = 1 << 7,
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
                headers.RegisterHeaderScope(new GUIContent("Surface"), (uint)Expandable.Surface, DrawSurface);
                headers.RegisterHeaderScope(new GUIContent("Underwater"), (uint)Expandable.Underwater, DrawUnderwater);
                headers.RegisterHeaderScope(new GUIContent("Waves"), (uint)Expandable.Waves, DrawWaves);
                headers.RegisterHeaderScope(new GUIContent("Ripples"), (uint)Expandable.Ripples, DrawRipples);
                headers.RegisterHeaderScope(new GUIContent("Reflections"), (uint)Expandable.Reflections, DrawReflections);
                headers.RegisterHeaderScope(new GUIContent("Foam"), (uint)Expandable.Foam, DrawFoam);
                headers.RegisterHeaderScope(new GUIContent("Shoreline"), (uint)Expandable.Shoreline, DrawShoreline);
                headers.RegisterHeaderScope(new GUIContent("Quality Settings"), (uint)Expandable.Quality, DrawQuality);
                headersRegistered = true;
            }

            headers.DrawHeaders(materialEditor, (Material)materialEditor.target);

            // the default inspector draws this at the bottom; a custom one loses it unless asked
            materialEditor.RenderQueueField();
        }

        void DrawProperty(string propertyName)
        {
            MaterialProperty property = FindProperty(propertyName, properties);
            materialEditor.ShaderProperty(property, property.displayName);
        }

        bool IsEnabled(string togglePropertyName)
        {
            MaterialProperty toggle = FindProperty(togglePropertyName, properties);
            // a multi-selection that disagrees counts as on, so its settings stay reachable
            return toggle.floatValue > 0.5f || toggle.hasMixedValue;
        }

        void DrawFeature(string togglePropertyName, params string[] settingNames)
        {
            DrawProperty(togglePropertyName);
            if (!IsEnabled(togglePropertyName)) return;

            EditorGUI.indentLevel++;
            foreach (string settingName in settingNames)
            {
                DrawProperty(settingName);
            }
            EditorGUI.indentLevel--;
        }

        void DrawSurface(Material material)
        {
            DrawProperty("_Roughness");
        }

        void DrawUnderwater(Material material)
        {
            DrawProperty("_AbsorptionDensity");
            DrawProperty("_ScatterColor");
            DrawFeature("_Caustics", "_CausticsStrength");
            DrawFeature("_Refraction", "_RefractionStrength", "_RefractionFadeDepth");
        }

        void DrawWaves(Material material)
        {
            DrawFeature("_Gerstner", "_GerstnerWavelength", "_GerstnerSteepness");
            if (IsEnabled("_Gerstner"))
            {
                EditorGUILayout.HelpBox("Needs a Saga Water Grid component on the water object. The grid follows the camera; the transform only sets the water height.", MessageType.Info);
            }
        }

        void DrawRipples(Material material)
        {
            DrawFeature("_WindPatches", "_WindPatchCalm", "_WindGustScaleMultiplier");
            EditorGUILayout.HelpBox("Ripple drift direction and gust patches come from the scene's Saga Wind component.", MessageType.Info);
            DrawFeature("_Ripples", "_RippleWavelength", "_RippleStrength", "_RippleSpeed", "_StillWater");
            if (IsEnabled("_StillWater"))
            {
                EditorGUILayout.HelpBox("Still Water ignores the wind's direction. Turn off Wind Gusts and Gerstner Waves too, since both travel.", MessageType.Info);
            }
        }

        void DrawFoam(Material material)
        {
            DrawFeature("_Foam", "_FoamWidth", "_FoamAlbedo", "_FoamOpacity");
        }

        void DrawQuality(Material material)
        {
            DrawProperty("_ScatterPhase");
            DrawProperty("_CausticsDispersion");
        }

        void DrawReflections(Material material)
        {
            DrawFeature("_SSR", "_SSRMaxDistance", "_SSRThickness");
        }

        void DrawShoreline(Material material)
        {
            DrawProperty("_ShoreEdgeSoftness");
            DrawProperty("_ShoreEdgeNoiseSize");
            DrawProperty("_ShoreEdgeNoiseDepth");
            DrawFeature("_Swash", "_SwashHeight", "_SwashPeriod", "_SwashNoiseSize", "_SwashVariation");
            if (IsEnabled("_Swash"))
            {
                EditorGUILayout.HelpBox("Raise the water object by Swash Height so the mesh covers the whole run-up zone.", MessageType.Info);
            }
        }
    }
}
