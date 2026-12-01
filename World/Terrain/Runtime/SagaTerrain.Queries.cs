using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // world-space answers about the ground, for gameplay and tools: height and normal match the collider, layer weights and paint match what the shader draws
    public partial class SagaTerrain
    {
        static readonly List<SagaTerrain> ActiveTerrains = new List<SagaTerrain>();

        // SAGA_TERRAIN_SEED_1-3 in TerrainBands.hlsl, indexed by layer (layer 0 owns no boundary); changing either side alone moves the C# bands off the drawn ones
        static readonly Vector2[] EdgeNoiseSeeds = { Vector2.zero, Vector2.zero, new Vector2(41.7f, -13.2f), new Vector2(-27.9f, 58.4f) };
        // SAGA_TERRAIN_PAINT_SEED_1-2 in TerrainBands.hlsl, indexed by paint slot
        static readonly Vector2[] PaintNoiseSeeds = { new Vector2(-63.4f, -29.8f), new Vector2(88.2f, 7.6f) };
        // looked up once: SamplePaint runs per footstep, and a string lookup hashes the name every call
        static readonly int[] PaintNoiseIds = { Shader.PropertyToID("_Layer4PaintNoise"), Shader.PropertyToID("_Layer5PaintNoise") };
        static readonly int[] PaintNoiseScaleIds = { Shader.PropertyToID("_Layer4PaintNoiseScale"), Shader.PropertyToID("_Layer5PaintNoiseScale") };

        // the enabled terrain whose square covers this XZ, or null; lets footstep code find the ground without holding a reference
        public static SagaTerrain FindAt(Vector3 worldPosition)
        {
            foreach (SagaTerrain terrain in ActiveTerrains)
            {
                if (terrain.Contains(worldPosition))
                    return terrain;
            }
            return null;
        }

        // metres from the terrain's minimum corner along X and Z, the space the data's grid and the paint brush work in
        public Vector2 WorldToTerrain(Vector3 worldPosition)
        {
            return ToCornerSpace(worldPosition);
        }

        // only XZ is tested: the terrain is a heightfield, so everything above or below its square counts as over it
        public bool Contains(Vector3 worldPosition)
        {
            if (builtData == null)
                return false;
            Vector2 local = ToCornerSpace(worldPosition);
            return local.x >= 0f && local.y >= 0f && local.x <= builtData.Size && local.y <= builtData.Size;
        }

        // the box any ground this terrain can hold fits inside: its square, and the full encodable height range around its origin; false until the terrain has been built
        public bool TryGetWorldBounds(out Bounds bounds)
        {
            bounds = default;
            if (builtData == null)
                return false;
            Vector3 origin = transform.position;
            float bottom = origin.y + SagaTerrainData.MinHeight;
            float top = origin.y + SagaTerrainData.MaxHeight;
            bounds = new Bounds(new Vector3(origin.x, (bottom + top) * 0.5f, origin.z), new Vector3(builtData.Size, top - bottom, builtData.Size));
            return true;
        }

        // (minX, minZ, size, originY), the material's _TerrainBounds layout, so every shader reading a terrain heightmap shares one uv remap; the chunks are placed relative to this transform without rotation or scale, so its position alone locates the terrain
        Vector4 BoundsVector
        {
            get
            {
                Vector3 origin = transform.position;
                float halfSize = builtData.Size * 0.5f;
                return new Vector4(origin.x - halfSize, origin.z - halfSize, builtData.Size, origin.y);
            }
        }

        // the finest mesh's heights as an RFloat texture relative to bounds.w, for GPU placement; fetch it every frame, since a rebuild at a new resolution or stride replaces the texture and destroys the old one
        public bool TryGetSurfaceHeightmap(out Texture2D heightmap, out Vector4 bounds)
        {
            heightmap = null;
            bounds = default;
            if (builtData == null)
                return false;
            if (surfaceHeightmap == null)
                BuildSurfaceHeightmap();
            heightmap = surfaceHeightmap;
            bounds = BoundsVector;
            return true;
        }

        // world Y of the ground under this XZ, read off the same triangles the collider uses, so objects placed with it sit exactly on what physics walks on; outside the square it clamps to the edge
        public float SampleHeight(Vector3 worldPosition)
        {
            if (builtData == null)
                return transform.position.y;

            GridCell cell = CellAt(worldPosition);
            float corner = builtData.Height(cell.gridX, cell.gridZ);
            float alongX = builtData.Height(cell.gridX + cell.stride, cell.gridZ);
            float alongZ = builtData.Height(cell.gridX, cell.gridZ + cell.stride);
            float opposite = builtData.Height(cell.gridX + cell.stride, cell.gridZ + cell.stride);

            // each cell is two triangles split along the diagonal from (1, 0) to (0, 1), as the chunk meshes are built, so this is the plane of the triangle actually under the point
            float height = cell.fractionX + cell.fractionZ <= 1f
                ? corner + cell.fractionX * (alongX - corner) + cell.fractionZ * (alongZ - corner)
                : opposite + (1f - cell.fractionX) * (alongZ - opposite) + (1f - cell.fractionZ) * (alongX - opposite);
            return height + transform.position.y;
        }

        // the smooth shading normal the finest mesh interpolates across this point, not its flat triangle normal, so things aligned to the ground don't snap between facets as they move
        public Vector3 SampleNormal(Vector3 worldPosition)
        {
            if (builtData == null)
                return Vector3.up;

            GridCell cell = CellAt(worldPosition);
            Vector3 near = Vector3.Lerp(builtData.Normal(cell.gridX, cell.gridZ, cell.stride), builtData.Normal(cell.gridX + cell.stride, cell.gridZ, cell.stride), cell.fractionX);
            Vector3 far = Vector3.Lerp(builtData.Normal(cell.gridX, cell.gridZ + cell.stride, cell.stride), builtData.Normal(cell.gridX + cell.stride, cell.gridZ + cell.stride, cell.stride), cell.fractionX);
            return Vector3.Lerp(near, far, cell.fractionZ).normalized;
        }

        // 0 on flat ground, 90 on a vertical face
        public float SampleSlope(Vector3 worldPosition)
        {
            return Vector3.Angle(SampleNormal(worldPosition), Vector3.up);
        }

        // each band layer's share of the ground here, x = layer 0 to w = layer 3, summing to 1; the bands alone, before paint covers them and before height blending, which needs the height maps' texels, so inside a transition it gives the blend's proportions rather than which texel won
        public Vector4 SampleLayerWeights(Vector3 worldPosition)
        {
            Material source = runtimeMaterial != null ? runtimeMaterial : material;
            if (builtData == null || source == null)
                return new Vector4(1f, 0f, 0f, 0f);

            float worldHeight = SampleHeight(worldPosition);
            var positionXZ = new Vector2(worldPosition.x, worldPosition.z);
            int layersInUse = LayersInUse;

            float coverage1 = layersInUse > 1 ? Coverage(source, 1, worldHeight, positionXZ) : 0f;
            float coverage2 = layersInUse > 2 ? Coverage(source, 2, worldHeight, positionXZ) : 0f;
            float coverage3 = layersInUse > 3 ? Coverage(source, 3, worldHeight, positionXZ) : 0f;

            // the same stacking as the shader: each layer covers everything below it
            return new Vector4(
                (1f - coverage1) * (1f - coverage2) * (1f - coverage3),
                coverage1 * (1f - coverage2) * (1f - coverage3),
                coverage2 * (1f - coverage3),
                coverage3);
        }

        // the band settings the terrain draws with, one component per layer (x = layer 0, which owns no boundary and is unused)
        public struct Bands
        {
            public Vector4 startHeight;
            public Vector4 transitionWidth;
            public Vector4 edgeNoise;
            public Vector4 edgeNoiseScale;
            public int layerCount;
            // per paint slot, x = slot 1, for GPU code that evaluates SagaTerrainPaintBreakup itself
            public Vector2 paintNoise;
            public Vector2 paintNoiseScale;
        }

        // for GPU code that evaluates SagaTerrainCoverage itself, so it agrees with the drawn bands; read every frame, since the editor recopies the material whenever a band setting changes
        public bool TryGetBands(out Bands bands)
        {
            bands = default;
            Material source = runtimeMaterial != null ? runtimeMaterial : material;
            if (source == null)
                return false;
            for (int layer = 1; layer < LayerCount; layer++)
            {
                string prefix = $"_Layer{layer}";
                bands.startHeight[layer] = source.GetFloat(prefix + "StartHeight");
                bands.transitionWidth[layer] = source.GetFloat(prefix + "TransitionWidth");
                bands.edgeNoise[layer] = source.GetFloat(prefix + "EdgeNoise");
                bands.edgeNoiseScale[layer] = source.GetFloat(prefix + "EdgeNoiseScale");
            }
            bands.layerCount = LayersInUse;
            for (int slot = 0; slot < SagaTerrainData.PaintSlotCount; slot++)
            {
                bands.paintNoise[slot] = source.GetFloat(PaintNoiseIds[slot]);
                bands.paintNoiseScale[slot] = source.GetFloat(PaintNoiseScaleIds[slot]);
            }
            return true;
        }

        // each paint slot's painted amount here, x = slot 1, y = slot 2, 0-1; a slot without a Saga/Standard material reads 0, as the shader ignores its paint
        public Vector2 SamplePaint(Vector3 worldPosition)
        {
            if (builtData == null)
                return Vector2.zero;
            Vector2 local = ToCornerSpace(worldPosition);
            Vector2 paint = builtData.SamplePaint(local.x, local.y);
            paint = new Vector2(PaintSlotInUse(0) ? paint.x : 0f, PaintSlotInUse(1) ? paint.y : 0f);

            // the shader frays the edge per pixel, so footsteps have to fray it the same way to agree with what's drawn
            Material source = runtimeMaterial != null ? runtimeMaterial : material;
            if (source == null)
                return paint;
            var positionXZ = new Vector2(worldPosition.x, worldPosition.z);
            for (int slot = 0; slot < SagaTerrainData.PaintSlotCount; slot++)
                paint[slot] = PaintBreakup(paint[slot], positionXZ, source.GetFloat(PaintNoiseIds[slot]), source.GetFloat(PaintNoiseScaleIds[slot]), PaintNoiseSeeds[slot]);
            return paint;
        }

        // C# twin of SagaTerrainPaintBreakup
        static float PaintBreakup(float paint, Vector2 positionXZ, float strength, float noiseScale, Vector2 seedOffset)
        {
            float transition = 4f * paint * (1f - paint);
            return Mathf.Clamp01(paint + EdgeNoise(positionXZ, noiseScale, seedOffset) * strength * transition);
        }

        // the layer with the largest share here, paint included: 0-3 are the bands, FirstPaintLayer + slot a paint slot; inside a transition the answer flips where the shares cross, not texel by texel
        public int SampleDominantLayer(Vector3 worldPosition)
        {
            Vector4 weights = SampleLayerWeights(worldPosition);
            Vector2 paint = SamplePaint(worldPosition);
            // C# twin of SagaTerrainPaintShares: slot 2 lies over slot 1, and both over the bands
            float bandShare = (1f - paint.x) * (1f - paint.y);
            float slot1Share = paint.x * (1f - paint.y);
            float slot2Share = paint.y;

            int dominant = 0;
            float dominantShare = weights[0] * bandShare;
            for (int i = 1; i < LayerCount; i++)
            {
                if (weights[i] * bandShare > dominantShare)
                {
                    dominant = i;
                    dominantShare = weights[i] * bandShare;
                }
            }
            if (slot1Share > dominantShare)
            {
                dominant = FirstPaintLayer;
                dominantShare = slot1Share;
            }
            if (slot2Share > dominantShare)
                dominant = FirstPaintLayer + 1;
            return dominant;
        }

        // the Standard material on the dominant layer or paint slot, which is what footstep and effect tables usually key on; null if that slot is empty
        public Material SampleDominantLayerMaterial(Vector3 worldPosition)
        {
            int layer = SampleDominantLayer(worldPosition);
            if (layer >= FirstPaintLayer)
                return paintMaterials[layer - FirstPaintLayer];
            return layer < layerMaterials.Length ? layerMaterials[layer] : null;
        }

        struct GridCell
        {
            public int gridX;
            public int gridZ;
            public int stride;
            public float fractionX;
            public float fractionZ;
        }

        // metres from the terrain's minimum corner; the chunks are placed off this transform's position without rotation or scale
        Vector2 ToCornerSpace(Vector3 worldPosition)
        {
            float halfSize = builtData.Size * 0.5f;
            return new Vector2(worldPosition.x - transform.position.x + halfSize, worldPosition.z - transform.position.z + halfSize);
        }

        // the finest mesh cell under the point; its corners are every stride-th height sample, the same ones the collider's vertices sit on
        GridCell CellAt(Vector3 worldPosition)
        {
            Vector2 local = ToCornerSpace(worldPosition);
            int stride = EffectiveStride();
            int cells = (builtData.Resolution - 1) / stride;
            float cellSize = builtData.Spacing * stride;

            float cellCoordinateX = Mathf.Clamp(local.x / cellSize, 0f, cells);
            float cellCoordinateZ = Mathf.Clamp(local.y / cellSize, 0f, cells);
            int cellX = Mathf.Min((int)cellCoordinateX, cells - 1);
            int cellZ = Mathf.Min((int)cellCoordinateZ, cells - 1);

            return new GridCell
            {
                gridX = cellX * stride,
                gridZ = cellZ * stride,
                stride = stride,
                fractionX = cellCoordinateX - cellX,
                fractionZ = cellCoordinateZ - cellZ,
            };
        }

        // C# twin of SagaTerrainCoverage in TerrainSurface.hlsl
        static float Coverage(Material source, int layer, float worldHeight, Vector2 positionXZ)
        {
            string prefix = $"_Layer{layer}";
            float startHeight = source.GetFloat(prefix + "StartHeight");
            float transitionWidth = source.GetFloat(prefix + "TransitionWidth");
            float edgeNoise = source.GetFloat(prefix + "EdgeNoise");
            float edgeNoiseScale = source.GetFloat(prefix + "EdgeNoiseScale");

            float height = worldHeight + EdgeNoise(positionXZ, edgeNoiseScale, EdgeNoiseSeeds[layer]) * edgeNoise;
            float halfWidth = Mathf.Max(transitionWidth, 1e-3f) * 0.5f;
            return ShaderSmoothstep(startHeight - halfWidth, startHeight + halfWidth, height);
        }

        // HLSL's smoothstep; Mathf.SmoothStep takes its arguments in a different order and means something else
        static float ShaderSmoothstep(float edge0, float edge1, float value)
        {
            float fraction = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return fraction * fraction * (3f - 2f * fraction);
        }

        static float Fraction(float value)
        {
            return value - Mathf.Floor(value);
        }

        // C# twin of SagaTerrainHash: the same arithmetic in the same order, so the bands wobble identically on CPU and GPU, give or take float rounding
        static float Hash(Vector2 cell)
        {
            float scrambledX = Fraction(cell.x * 0.1031f);
            float scrambledY = Fraction(cell.y * 0.1031f);
            float scrambledZ = Fraction(cell.x * 0.1031f);
            float mixed = scrambledX * (scrambledY + 33.33f) + scrambledY * (scrambledZ + 33.33f) + scrambledZ * (scrambledX + 33.33f);
            scrambledX += mixed;
            scrambledY += mixed;
            scrambledZ += mixed;
            return Fraction((scrambledX + scrambledY) * scrambledZ);
        }

        // C# twin of SagaTerrainValueNoise
        static float ValueNoise(Vector2 position)
        {
            var cell = new Vector2(Mathf.Floor(position.x), Mathf.Floor(position.y));
            var fraction = new Vector2(position.x - cell.x, position.y - cell.y);
            var blend = new Vector2(fraction.x * fraction.x * (3f - 2f * fraction.x), fraction.y * fraction.y * (3f - 2f * fraction.y));
            float bottom = Mathf.Lerp(Hash(cell), Hash(cell + new Vector2(1f, 0f)), blend.x);
            float top = Mathf.Lerp(Hash(cell + new Vector2(0f, 1f)), Hash(cell + new Vector2(1f, 1f)), blend.x);
            return Mathf.Lerp(bottom, top, blend.y) * 2f - 1f;
        }

        // C# twin of SagaTerrainEdgeNoise
        static float EdgeNoise(Vector2 positionXZ, float noiseScale, Vector2 seedOffset)
        {
            Vector2 position = positionXZ / Mathf.Max(noiseScale, 0.01f) + seedOffset;
            return ValueNoise(position) * 0.67f + ValueNoise(position * 2.03f + new Vector2(17.1f, 17.1f)) * 0.33f;
        }
    }
}
