using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // copies a Saga/Standard material into one layer slot of a Saga/Terrain material, translating Standard's names and tiling into the terrain's
    public static class SagaTerrainLayerCopy
    {
        public const string StandardShaderName = "Saga/Standard";

        public static void Apply(Material terrain, int layerIndex, Material source)
        {
            // an empty slot keeps whatever the terrain material itself holds for that layer
            if (source == null || source.shader == null || source.shader.name != StandardShaderName)
                return;

            string prefix = $"_Layer{layerIndex}";
            // a null texture makes the terrain fall back to its property default (white, bump, grey), the same as an empty slot in Standard
            terrain.SetTexture(prefix + "BaseMap", source.GetTexture("_BaseMap"));
            terrain.SetColor(prefix + "BaseColor", source.GetColor("_BaseColor"));
            terrain.SetTexture(prefix + "NormalMap", source.GetTexture("_NormalMap"));
            terrain.SetFloat(prefix + "NormalScale", source.GetFloat("_NormalScale"));
            terrain.SetTexture(prefix + "ORMMap", source.GetTexture("_ORMMap"));
            terrain.SetFloat(prefix + "Roughness", source.GetFloat("_Roughness"));
            terrain.SetFloat(prefix + "Metallic", source.GetFloat("_Metallic"));
            terrain.SetFloat(prefix + "OcclusionStrength", source.GetFloat("_OcclusionStrength"));
            // Standard's POM height map holds the same data height blending needs
            terrain.SetTexture(prefix + "HeightMap", source.GetTexture("_HeightMap"));
            terrain.SetFloat(prefix + "MetresPerTile", MetresPerTile(source));

            // the toggle, not the keyword: Standard drops _HEX_TILING under World UV because triplanar would need it per projection, but the terrain projects straight down, so it still applies
            terrain.SetFloat(prefix + "HexTiling", source.GetFloat("_HexTiling") > 0.5f ? 1f : 0f);
            terrain.SetFloat(prefix + "HexBlendSharpness", source.GetFloat("_HexBlendSharpness"));
            terrain.SetFloat(prefix + "HexFeatureBias", source.GetFloat("_HexFeatureBias"));

            Texture macroMap = source.GetTexture("_MacroMap");
            terrain.SetTexture(prefix + "MacroMap", macroMap);
            terrain.SetFloat(prefix + "MacroTiling", source.GetFloat("_MacroTiling"));
            // Standard switches macro variation on by assigning the map, so the terrain reads an empty slot as strength 0 and skips the fetch
            terrain.SetFloat(prefix + "MacroStrength", macroMap != null ? source.GetFloat("_MacroStrength") : 0f);

            terrain.SetFloat(prefix + "POM", source.GetFloat("_POM") > 0.5f ? 1f : 0f);
            // Standard's depth is metres under World UV and uv units otherwise; one uv unit is one tile, so multiplying by the tile size gives metres either way
            float depth = source.GetFloat("_POMDepth");
            terrain.SetFloat(prefix + "POMDepth", source.IsKeywordEnabled("_WORLD_UV") ? depth : depth * MetresPerTile(source));
            terrain.SetFloat(prefix + "POMMin", source.GetFloat("_POMMin"));
            terrain.SetFloat(prefix + "POMMax", source.GetFloat("_POMMax"));
            terrain.SetFloat(prefix + "POMSteps", source.GetFloat("_POMSteps"));
            terrain.SetFloat(prefix + "POMMinSteps", source.GetFloat("_POMMinSteps"));
            // the toggle, not the keyword: Standard drops _POM_SELF_SHADOW under World UV because triplanar would need a march per projection, but the terrain marches once, straight down
            terrain.SetFloat(prefix + "POMShadow", source.GetFloat("_POMShadow") > 0.5f ? 1f : 0f);
            terrain.SetFloat(prefix + "POMShadowHardness", source.GetFloat("_POMShadowHardness"));
        }

        // terrain uvs are world metres; under World UV Standard already states metres per repeat, otherwise its tiling is repeats per uv unit, which on the terrain is per metre
        public static float MetresPerTile(Material source)
        {
            if (source.IsKeywordEnabled("_WORLD_UV"))
                return source.GetFloat("_MetresPerTile");
            return 1f / Mathf.Max(source.GetTextureScale("_BaseMap").x, 1e-4f);
        }

        // Standard features the terrain shader doesn't implement per layer; their settings are ignored on the ground
        public static List<string> UnsupportedFeatures(Material source)
        {
            var features = new List<string>();
            if (source == null)
                return features;
            if (source.shader == null || source.shader.name != StandardShaderName)
            {
                features.Add($"isn't a {StandardShaderName} material, so it's skipped");
                return features;
            }

            if (source.IsKeywordEnabled("_DETAIL"))
                features.Add("detail maps");
            if (source.IsKeywordEnabled("_EMISSION"))
                features.Add("emission");
            if (source.IsKeywordEnabled("_WORLD_UV"))
                features.Add("triplanar projection (its Metres Per Texture Repeat still sets the tiling)");
            Vector2 offset = source.GetTextureOffset("_BaseMap");
            Vector2 scale = source.GetTextureScale("_BaseMap");
            if (!source.IsKeywordEnabled("_WORLD_UV") && (offset != Vector2.zero || !Mathf.Approximately(scale.x, scale.y)))
                features.Add("tiling offset and non-square tiling (only tiling X is used)");
            return features;
        }
    }
}
