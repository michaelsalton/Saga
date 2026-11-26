using System;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Rendering.Editor
{
    public class StandardShaderGUI : ShaderGUI
    {
        // one bit per header; the list stores open/closed state as a mask
        [Flags]
        enum Expandable : uint
        {
            SurfaceOptions = 1 << 0,
            SurfaceInputs = 1 << 1,
            WorldUV = 1 << 2,
            POM = 1 << 3,
            Emission = 1 << 4,
            Detail = 1 << 5,
            Reflections = 1 << 6,
            AA = 1 << 7,
            Quality = 1 << 8,
            TilingVariation = 1 << 9,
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
                headers.RegisterHeaderScope(new GUIContent("Detail Inputs"), (uint)Expandable.Detail, DrawDetailInputs);
                headers.RegisterHeaderScope(new GUIContent("Tiling Variation"), (uint)Expandable.TilingVariation, DrawTilingVariation);
                headers.RegisterHeaderScope(new GUIContent("World Space UVs"), (uint)Expandable.WorldUV, DrawWorldUV);
                headers.RegisterHeaderScope(new GUIContent("Anti-Aliasing"), (uint)Expandable.AA, DrawAA);
                headers.RegisterHeaderScope(new GUIContent("Parallax Occlusion Mapping"), (uint)Expandable.POM, DrawPOM);
                headers.RegisterHeaderScope(new GUIContent("Reflections"), (uint)Expandable.Reflections, DrawReflections);
                headers.RegisterHeaderScope(new GUIContent("Emission"), (uint)Expandable.Emission, DrawEmission);
                headers.RegisterHeaderScope(new GUIContent("Quality Settings"), (uint)Expandable.Quality, DrawQuality);
                headersRegistered = true;
            }

            headers.DrawHeaders(materialEditor, (Material)materialEditor.target);

            // the default inspector draws these at the bottom; a custom one loses them unless asked
            materialEditor.RenderQueueField();
            materialEditor.EnableInstancingField();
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

        void DrawSurfaceOptions(Material material)
        {
            DrawProperty("_Surface");
            DrawProperty("_AlphaClip");
            if (IsEnabled("_AlphaClip"))
            {
                EditorGUI.indentLevel++;
                DrawProperty("_Cutoff");
                EditorGUI.indentLevel--;
            }
            DrawProperty("_Cull");
            DrawProperty("_CastShadows");
            DrawProperty("_ReceiveShadows");
        }

        void DrawSurfaceInputs(Material material)
        {
            MaterialProperty baseMap = FindProperty("_BaseMap", properties);
            materialEditor.TexturePropertySingleLine(new GUIContent("Base Map"), baseMap, FindProperty("_BaseColor", properties));
            materialEditor.TexturePropertySingleLine(new GUIContent("Normal Map"), FindProperty("_NormalMap", properties), FindProperty("_NormalScale", properties));
            materialEditor.TexturePropertySingleLine(new GUIContent("ORM"), FindProperty("_ORMMap", properties));
            DrawProperty("_Roughness");
            DrawProperty("_Metallic");
            DrawProperty("_OcclusionStrength");

            MaterialProperty worldUV = FindProperty("_WorldUV", properties);
            // triplanar UVs come from world position and Metres Per Repeat, so _BaseMap_ST is unused there
            if (worldUV.floatValue < 0.5f || worldUV.hasMixedValue)
                materialEditor.TextureScaleOffsetProperty(baseMap);
        }

        void DrawDetailInputs(Material material)
        {
            materialEditor.TexturePropertySingleLine(new GUIContent("Mask"), FindProperty("_DetailMask", properties));
            MaterialProperty detailAlbedo = FindProperty("_DetailAlbedoMap", properties);
            materialEditor.TexturePropertySingleLine(new GUIContent("Base Map"), detailAlbedo, FindProperty("_DetailAlbedoMapScale", properties));
            materialEditor.TexturePropertySingleLine(new GUIContent("Normal Map"), FindProperty("_DetailNormalMap", properties), FindProperty("_DetailNormalMapScale", properties));
            materialEditor.TextureScaleOffsetProperty(detailAlbedo);
        }

        void DrawTilingVariation(Material material)
        {
            bool worldUV = material.IsKeywordEnabled("_WORLD_UV");
            // ValidateMaterial keeps the keyword off under World UV, so the toggle would do nothing there
            using (new EditorGUI.DisabledScope(worldUV))
            {
                DrawProperty("_HexTiling");
                if (IsEnabled("_HexTiling"))
                {
                    EditorGUI.indentLevel++;
                    DrawProperty("_HexBlendSharpness");
                    DrawProperty("_HexFeatureBias");
                    EditorGUI.indentLevel--;
                }
            }
            using (new EditorGUI.DisabledScope(worldUV))
            {
                materialEditor.TexturePropertySingleLine(new GUIContent("Macro Map"), FindProperty("_MacroMap", properties), FindProperty("_MacroStrength", properties));
                DrawProperty("_MacroTiling");
            }
        }


        void DrawWorldUV(Material material)
        {
            DrawProperty("_WorldUV");
            if (!IsEnabled("_WorldUV"))
                return;

            EditorGUI.indentLevel++;
            DrawProperty("_MetresPerTile");
            DrawProperty("_TriplanarSharpness");
            EditorGUI.indentLevel--;
        }

        void DrawAA(Material material)
        {
            DrawProperty("_SpecularAA");
        }

        void DrawPOM(Material material)
        {
            DrawProperty("_POM");
            if (!IsEnabled("_POM"))
                return;

            EditorGUI.indentLevel++;
            materialEditor.TexturePropertySingleLine(new GUIContent("Height Map"), FindProperty("_HeightMap", properties));
            DrawProperty("_POMDepth");
            DrawProperty("_POMSteps");
            DrawProperty("_POMMinSteps");
            DrawProperty("_POMMin");
            DrawProperty("_POMMax");
            MaterialProperty worldUV = FindProperty("_WorldUV", properties);
            // triplanar uv has no edges to clip against
            using (new EditorGUI.DisabledScope(worldUV.floatValue > 0.5f && !worldUV.hasMixedValue))
            {
                DrawProperty("_POMSilhouette");
                DrawProperty("_POMShadow");
                if (IsEnabled("_POMShadow"))
                {
                    EditorGUI.indentLevel++;
                    DrawProperty("_POMShadowHardness");
                    EditorGUI.indentLevel--;
                }
            }
            EditorGUI.indentLevel--;
        }

        void DrawReflections(Material material)
        {
            DrawProperty("_EnvironmentReflections");
        }

        void DrawEmission(Material material)
        {
            DrawProperty("_Emission");
            if (!IsEnabled("_Emission"))
                return;

            EditorGUI.indentLevel++;
            // the HDR variant opens the intensity picker; the plain single-line one would clamp the color to 0-1
            materialEditor.TexturePropertyWithHDRColor(new GUIContent("Emissive Map"), FindProperty("_EmissiveMap", properties), FindProperty("_EmissionColor", properties), false);
            DrawProperty("_EmissiveIntensity");
            // Realtime / Baked / None: whether the glow lights other surfaces through GI
            materialEditor.LightmapEmissionFlagsProperty(MaterialEditor.kMiniTextureFieldLabelIndentLevel, true);
            EditorGUI.indentLevel--;
        }

        void DrawQuality(Material material)
        {
            DrawProperty("_MultiScatter");
            DrawProperty("_EnergyBalance");
            DrawProperty("_SpecularOcclusion");
        }

        public override void ValidateMaterial(Material material)
        {
            MaterialGlobalIlluminationFlags flags = material.globalIlluminationFlags;
            // the lightmapper skips a material's Meta emission entirely while EmissiveIsBlack is set
            if (material.IsKeywordEnabled("_EMISSION"))
                flags &= ~MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            else
                flags |= MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            material.globalIlluminationFlags = flags;

            // no checkbox: assigning either map is the switch
            bool hasDetail = material.GetTexture("_DetailAlbedoMap") != null || material.GetTexture("_DetailNormalMap") != null;
            if (hasDetail)
                material.EnableKeyword("_DETAIL");
            else
                material.DisableKeyword("_DETAIL");

            bool worldUV = material.IsKeywordEnabled("_WORLD_UV");
            // triplanar would need its own hex cells per projection, up to nine samples per map
            bool hexTiling = material.GetFloat("_HexTiling") > 0.5f && !worldUV;
            if (hexTiling)
                material.EnableKeyword("_HEX_TILING");
            else
                material.DisableKeyword("_HEX_TILING");

            // no checkbox: assigning the map is the switch
            if (material.GetTexture("_MacroMap") != null && !worldUV)
                material.EnableKeyword("_MACRO_VARIATION");
            else
                material.DisableKeyword("_MACRO_VARIATION");

            // one keyword gated here, so the depth passes don't also need _POM_ON and _WORLD_UV variants
            bool meshPOM = material.IsKeywordEnabled("_POM_ON") && !material.IsKeywordEnabled("_WORLD_UV");
            if (meshPOM && material.GetFloat("_POMSilhouette") > 0.5f)
                material.EnableKeyword("_POM_SILHOUETTE");
            else
                material.DisableKeyword("_POM_SILHOUETTE");
            // triplanar would need a shadow march per projection, up to three more loops per pixel
            if (meshPOM && material.GetFloat("_POMShadow") > 0.5f)
                material.EnableKeyword("_POM_SELF_SHADOW");
            else
                material.DisableKeyword("_POM_SELF_SHADOW");

            // URP's shadow-map pass skips any material whose ShadowCaster pass is disabled
            material.SetShaderPassEnabled("ShadowCaster", material.GetFloat("_CastShadows") > 0.5f);

            bool transparent = material.GetFloat("_Surface") > 0.5f;
            material.SetFloat("_DstBlend", (float)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_ZWrite", transparent ? 0f : 1f);
            bool alphaClip = material.GetFloat("_AlphaClip") > 0.5f;
            RenderQueue queue = transparent ? RenderQueue.Transparent : alphaClip ? RenderQueue.AlphaTest : RenderQueue.Geometry;
            material.SetOverrideTag("RenderType", transparent ? "Transparent" : alphaClip ? "TransparentCutout" : "Opaque");

            if (transparent)
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            else
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
    }
}
