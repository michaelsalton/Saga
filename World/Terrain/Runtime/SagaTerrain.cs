using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Saga.World
{
    // builds a SagaTerrainData asset into a grid of chunk meshes centred on this transform; chunks are rebuilt on enable and never saved with the scene
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Terrain")]
    public partial class SagaTerrain : MonoBehaviour
    {
        // 128 cells is 129 vertices a side, under the 65 536 vertices a 16-bit index buffer can address
        const int ChunkCells = 128;
        // each level halves the cells per side: 128, 64, 32, 16, 8
        const int LodCount = 5;
        // the screen height Pixel Error is measured against; the LODGroup's thresholds are fixed numbers, so they assume one screen size
        const float ReferenceScreenHeight = 1080f;
        public const int LayerCount = 4;

        [SerializeField] SagaTerrainData data;

        [Tooltip("A Saga/Terrain material holding the blend settings. Its layer slots are filled from Layer Materials.")]
        [SerializeField] Material material;

        [Tooltip("Saga/Standard materials, lowest height band first. Their textures and surface values are copied into the terrain material's layer slots.")]
        [SerializeField] Material[] layerMaterials = new Material[LayerCount];

        public enum MeshStride
        {
            EverySample = 1,
            Every2ndSample = 2,
            Every4thSample = 4,
            Every8thSample = 8,
        }

        [Tooltip("How many height samples one mesh triangle edge spans. Every 2nd Sample draws a quarter of the triangles. Lighting still reads the slope over the same span, and colliders follow the mesh.")]
        [SerializeField] MeshStride meshStride = MeshStride.EverySample;

        [Tooltip("How many pixels a coarser mesh may misplace the surface by, on a 1080-pixel-tall screen, before a chunk switches to a finer one. Lower keeps detail further out.")]
        [Range(0.5f, 20f)]
        [SerializeField] float pixelError = 3f;

        [Tooltip("Cooks a MeshCollider per chunk from its finest mesh. The slowest part of a rebuild; turn off while iterating on height.")]
        [SerializeField] bool generateColliders = true;

        [Tooltip("Rendering layers for LOD1 and coarser. Surface Cache GI traces every enabled renderer whatever the LODGroup draws, so a coarse level sitting just above the finest one blocks its sky rays and leaves dark blobs. Pick a layer the Surface Cache GI volume's Rendering Layer Mask leaves out, and add it to the Rendering Layers of every light that should reach distant terrain.")]
        [SerializeField] RenderingLayerMask coarseLevelLayers = RenderingLayerMask.defaultRenderingLayerMask;

        // chunk parents, each holding an LODGroup and one child renderer per level
        readonly List<GameObject> chunks = new List<GameObject>();
        // indexed chunk * LodCount + level
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        // metres each level strays from the finest mesh at its worst point, indexed like meshes; level 0 is always 0
        float[] chunkErrors;
        SagaTerrainData subscribedData;
        bool rebuildRequested;

        // what the chunks were last built from; queries and the material bounds read these, so pending inspector edits stay inert until Build
        SagaTerrainData builtData;
        bool builtColliders;
        MeshStride builtStride;

        // the terrain material with the layer materials copied in; a copy, so the asset never accumulates the layers' texture references
        Material runtimeMaterial;

        // the composed height downsampled for the Meta pass, which renders the whole terrain into one uv-space albedo map for GI
        Texture2D giHeightmap;
        // one GI texel per ~2 m at 1 km is far finer than a bounce needs, and 1 MB as floats
        const int GIHeightmapResolution = 513;
        // the samples the finest chunk mesh uses as vertices; built on first request, since only GPU placement needs this resolution
        Texture2D surfaceHeightmap;
        uint syncedHash;

        // the triangle layout depends only on the level's cell count, so one index list per level serves every chunk
        static int[][] levelTriangles;
        static Vector3[][] levelPositions;
        static Vector3[][] levelNormals;
        static Vector2[][] levelUVs;
        static float[] chunkHeights;

        public SagaTerrainData Data => data;
        public Material TerrainMaterial => material;
        public IReadOnlyList<Material> LayerMaterials => layerMaterials;

        // slots count up to the highest one assigned, so emptying the top slot removes that layer's band; one layer always draws, filling everything
        public int LayersInUse
        {
            get
            {
                for (int i = LayerCount - 1; i > 0; i--)
                {
                    if (layerMaterials != null && i < layerMaterials.Length && layerMaterials[i] != null)
                        return i + 1;
                }
                return 1;
            }
        }

        void OnEnable()
        {
            ActiveTerrains.Add(this);
            Subscribe();
            Rebuild();
            // Unity calls OnValidate just before OnEnable on load, and that request is already satisfied
            rebuildRequested = false;
#if UNITY_EDITOR
            EditorApplication.update += EditorTick;
#endif
        }

        void OnDisable()
        {
            ActiveTerrains.Remove(this);
#if UNITY_EDITOR
            EditorApplication.update -= EditorTick;
#endif
            Unsubscribe();
            DestroyChunks();
            DestroyOwned(runtimeMaterial);
            runtimeMaterial = null;
            DestroyOwned(giHeightmap);
            giHeightmap = null;
            DestroyOwned(surfaceHeightmap);
            surfaceHeightmap = null;
        }

        // Unity forbids destroying objects inside OnValidate, so the work waits for the next Update
        void OnValidate()
        {
            if (layerMaterials == null || layerMaterials.Length != LayerCount)
                System.Array.Resize(ref layerMaterials, LayerCount);
            rebuildRequested = true;
        }

        void Update()
        {
            if (!rebuildRequested)
                return;
            rebuildRequested = false;
            Subscribe();
            // deleted chunk objects are repaired straight away; setting changes wait for Build
            if (chunks.Exists(chunk => chunk == null))
            {
                Rebuild();
            }
            else
            {
                SyncMaterial(true);
                // switch distances come from the stored errors, so a Pixel Error change needs no new meshes
                ApplyLodThresholds();
                // a renderer setting, so it applies to the existing chunks without a Build
                ApplyCoarseLevelLayers();
            }
        }

        void ApplyCoarseLevelLayers()
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                // LOD0 keeps the default, so the GI world always holds the exact surface whichever level is drawn
                if (i % LodCount != 0 && renderers[i] != null)
                    renderers[i].renderingLayerMask = coarseLevelLayers;
            }
        }

#if UNITY_EDITOR
        // Unity raises no event when a material asset is edited, so the editor polls a hash of every source material and recopies only when it moves; also in Play mode, so material tweaks show while the game runs
        void EditorTick()
        {
            if (this == null)
                return;
            if (SyncMaterial(false))
                SceneView.RepaintAll();
        }
#endif

        uint SourceHash()
        {
            uint hash = material != null ? (uint)material.ComputeCRC() : 0u;
            foreach (Material layer in layerMaterials)
                hash = hash * 31u + (layer != null ? (uint)layer.ComputeCRC() : 0u);
            return hash;
        }

        // returns whether anything was copied
        bool SyncMaterial(bool force)
        {
            if (material == null)
            {
                if (runtimeMaterial == null)
                    return false;
                DestroyOwned(runtimeMaterial);
                runtimeMaterial = null;
                AssignMaterial();
                return true;
            }

            uint hash = SourceHash();
            bool needsCopy = runtimeMaterial == null || runtimeMaterial.shader != material.shader;
            if (!force && !needsCopy && hash == syncedHash)
                return false;

            if (needsCopy)
            {
                DestroyOwned(runtimeMaterial);
                runtimeMaterial = new Material(material)
                {
                    name = $"{material.name} (Layers)",
                    hideFlags = HideFlags.DontSave,
                };
                AssignMaterial();
            }

            // blend settings, lighting toggles and keywords come from the terrain material; layer slots are then overwritten from the layer materials
            runtimeMaterial.CopyPropertiesFromMaterial(material);
            int layersInUse = LayersInUse;
            for (int i = 0; i < layersInUse; i++)
                SagaTerrainLayerCopy.Apply(runtimeMaterial, i, layerMaterials[i]);
            // bands above the count get no coverage in the shader, so the layer below them runs to the top of the world
            runtimeMaterial.SetFloat("_LayerCount", layersInUse);

            // copying from the terrain material wipes these, so they're set again on every sync
            runtimeMaterial.SetTexture("_TerrainHeightmap", giHeightmap);
            // the built data, so a data asset assigned but not yet built doesn't move the bounds off the meshes
            if (builtData != null)
                runtimeMaterial.SetVector("_TerrainBounds", BoundsVector);
            syncedHash = hash;
            return true;
        }

        void AssignMaterial()
        {
            foreach (MeshRenderer chunkRenderer in renderers)
            {
                if (chunkRenderer != null)
                    chunkRenderer.sharedMaterial = runtimeMaterial;
            }
        }

        void Subscribe()
        {
            if (subscribedData == data)
                return;
            Unsubscribe();
            subscribedData = data;
            if (subscribedData != null)
                subscribedData.Changed += Rebuild;
        }

        void Unsubscribe()
        {
            if (subscribedData != null)
                subscribedData.Changed -= Rebuild;
            subscribedData = null;
        }

        // inspector edits to the data, stride or colliders don't rebuild on their own; Build applies them
        public bool NeedsBuild => data != builtData || generateColliders != builtColliders || meshStride != builtStride || (data != null && data.NeedsBuild);

        public void Build()
        {
            Subscribe();
            // composing raises Changed, which rebuilds every terrain on this data, this one included
            if (data != null && data.NeedsBuild)
                data.NotifyChanged();
            else
                Rebuild();
        }

        [ContextMenu("Recompose and Rebuild")]
        void RecomposeAndRebuild()
        {
            if (data != null)
                data.Compose();
            Rebuild();
        }

        // a chunk is always 128 mesh cells, so it spans 128 x stride samples; the stride halves until one chunk fits; built settings, so queries match the collider while an edit waits
        int EffectiveStride()
        {
            int stride = (int)builtStride;
            while (stride > 1 && ChunkCells * stride > builtData.Resolution - 1)
                stride /= 2;
            return stride;
        }

        // the data composes lazily on first read, and composes again itself whenever it raises Changed, so a rebuild never has to
        public void Rebuild()
        {
            builtData = data;
            builtColliders = generateColliders;
            builtStride = meshStride;
            if (data == null)
            {
                DestroyChunks();
                return;
            }

            // before the material sync, which hands this texture to the runtime material
            BuildGIHeightmap();
            // refreshed only once something has asked for it, so sculpting doesn't leave placement on the old heights
            if (surfaceHeightmap != null)
                BuildSurfaceHeightmap();
            SyncMaterial(true);
            BuildLevelBuffers();

            int stride = EffectiveStride();
            int chunksPerSide = (data.Resolution - 1) / (ChunkCells * stride);
            int chunkCount = chunksPerSide * chunksPerSide;
            // chunks are kept and their meshes rewritten in place; destroying and recreating hundreds of renderers in one frame trips URP's Surface Cache GI, which adds the new renderers before it removes the old ones
            if (chunks.Count != chunkCount || chunks.Exists(chunk => chunk == null))
            {
                DestroyChunks();
                for (int chunkZ = 0; chunkZ < chunksPerSide; chunkZ++)
                {
                    for (int chunkX = 0; chunkX < chunksPerSide; chunkX++)
                        CreateChunk(chunkX, chunkZ);
                }
            }

            // every chunk's errors are measured before any mesh is built, because a skirt's depth depends on its neighbours' errors too
            chunkErrors = new float[chunkCount * LodCount];
            for (int chunkZ = 0; chunkZ < chunksPerSide; chunkZ++)
            {
                for (int chunkX = 0; chunkX < chunksPerSide; chunkX++)
                    MeasureErrors(chunkZ * chunksPerSide + chunkX, chunkX, chunkZ, stride);
            }

            for (int chunkZ = 0; chunkZ < chunksPerSide; chunkZ++)
            {
                for (int chunkX = 0; chunkX < chunksPerSide; chunkX++)
                {
                    int chunkIndex = chunkZ * chunksPerSide + chunkX;
                    float skirtDepth = SkirtDepth(chunkX, chunkZ, chunksPerSide);
                    for (int level = 0; level < LodCount; level++)
                        UpdateLevelMesh(chunkIndex * LodCount + level, chunkX, chunkZ, stride, level, skirtDepth);
                    UpdateChunkObjects(chunkIndex);
                }
            }

            ApplyLodThresholds();
        }

        void CreateChunk(int chunkX, int chunkZ)
        {
            var chunk = new GameObject($"SagaTerrain {chunkX},{chunkZ}")
            {
                hideFlags = HideFlags.DontSave,
            };
            chunk.transform.SetParent(transform, false);
            LODGroup lodGroup = chunk.AddComponent<LODGroup>();
            lodGroup.fadeMode = LODFadeMode.None;
            chunks.Add(chunk);

            for (int level = 0; level < LodCount; level++)
            {
                var mesh = new Mesh
                {
                    name = $"SagaTerrain {chunkX},{chunkZ} LOD{level}",
                    hideFlags = HideFlags.DontSave,
                };
                meshes.Add(mesh);

                var levelObject = new GameObject($"LOD{level}")
                {
                    hideFlags = HideFlags.DontSave,
                };
                levelObject.transform.SetParent(chunk.transform, false);
                levelObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderers.Add(levelObject.AddComponent<MeshRenderer>());
            }
        }

        static void BuildLevelBuffers()
        {
            if (levelTriangles != null)
                return;
            levelTriangles = new int[LodCount][];
            levelPositions = new Vector3[LodCount][];
            levelNormals = new Vector3[LodCount][];
            levelUVs = new Vector2[LodCount][];
            for (int level = 0; level < LodCount; level++)
            {
                int cells = ChunkCells >> level;
                int verticesPerSide = cells + 1;
                // the grid plus one lowered copy of each of the four edges for the skirts
                int vertexCount = verticesPerSide * verticesPerSide + 4 * verticesPerSide;
                levelPositions[level] = new Vector3[vertexCount];
                levelNormals[level] = new Vector3[vertexCount];
                levelUVs[level] = new Vector2[vertexCount];
                levelTriangles[level] = BuildTriangles(cells);
            }
            chunkHeights = new float[(ChunkCells + 1) * (ChunkCells + 1)];
        }

        // skirt vertices follow the grid, edge by edge: bottom (z = 0), top (z = cells), left (x = 0), right (x = cells)
        static int EdgeVertex(int edge, int step, int cells)
        {
            int verticesPerSide = cells + 1;
            switch (edge)
            {
                case 0: return step;
                case 1: return cells * verticesPerSide + step;
                case 2: return step * verticesPerSide;
                default: return step * verticesPerSide + cells;
            }
        }

        static int[] BuildTriangles(int cells)
        {
            int verticesPerSide = cells + 1;
            var triangles = new int[cells * cells * 6 + 4 * cells * 6];
            int index = 0;
            for (int z = 0; z < cells; z++)
            {
                for (int x = 0; x < cells; x++)
                {
                    int corner = z * verticesPerSide + x;
                    // clockwise seen from above, which Unity treats as the front face
                    triangles[index++] = corner;
                    triangles[index++] = corner + verticesPerSide;
                    triangles[index++] = corner + 1;
                    triangles[index++] = corner + 1;
                    triangles[index++] = corner + verticesPerSide;
                    triangles[index++] = corner + verticesPerSide + 1;
                }
            }

            int skirtStart = verticesPerSide * verticesPerSide;
            for (int edge = 0; edge < 4; edge++)
            {
                for (int step = 0; step < cells; step++)
                {
                    int top = EdgeVertex(edge, step, cells);
                    int topNext = EdgeVertex(edge, step + 1, cells);
                    int bottom = skirtStart + edge * verticesPerSide + step;
                    int bottomNext = bottom + 1;
                    // skirts face outward, the side a viewer on the neighbouring chunk sees through a crack; on the bottom and right edges the vertex order already runs left to right from outside, on the top and left it runs right to left, so the winding flips
                    if (edge == 0 || edge == 3)
                    {
                        triangles[index++] = top;
                        triangles[index++] = topNext;
                        triangles[index++] = bottomNext;
                        triangles[index++] = top;
                        triangles[index++] = bottomNext;
                        triangles[index++] = bottom;
                    }
                    else
                    {
                        triangles[index++] = topNext;
                        triangles[index++] = top;
                        triangles[index++] = bottom;
                        triangles[index++] = topNext;
                        triangles[index++] = bottom;
                        triangles[index++] = bottomNext;
                    }
                }
            }
            return triangles;
        }

        // how far each coarser level's surface sits from the finest mesh, at the finest mesh's vertices; this is the geometric error the switch distances are built from
        void MeasureErrors(int chunkIndex, int chunkX, int chunkZ, int stride)
        {
            int verticesPerSide = ChunkCells + 1;
            for (int z = 0; z < verticesPerSide; z++)
            {
                for (int x = 0; x < verticesPerSide; x++)
                    chunkHeights[z * verticesPerSide + x] = data.Height((chunkX * ChunkCells + x) * stride, (chunkZ * ChunkCells + z) * stride);
            }

            chunkErrors[chunkIndex * LodCount] = 0f;
            for (int level = 1; level < LodCount; level++)
            {
                int cellSpan = 1 << level;
                int cells = ChunkCells >> level;
                float worst = 0f;
                for (int z = 0; z < verticesPerSide; z++)
                {
                    int cellZ = Mathf.Min(z / cellSpan, cells - 1);
                    float fractionZ = (z - cellZ * cellSpan) / (float)cellSpan;
                    for (int x = 0; x < verticesPerSide; x++)
                    {
                        int cellX = Mathf.Min(x / cellSpan, cells - 1);
                        float fractionX = (x - cellX * cellSpan) / (float)cellSpan;

                        int nearX = cellX * cellSpan;
                        int nearZ = cellZ * cellSpan;
                        float corner = chunkHeights[nearZ * verticesPerSide + nearX];
                        float alongX = chunkHeights[nearZ * verticesPerSide + nearX + cellSpan];
                        float alongZ = chunkHeights[(nearZ + cellSpan) * verticesPerSide + nearX];
                        float opposite = chunkHeights[(nearZ + cellSpan) * verticesPerSide + nearX + cellSpan];

                        // the coarse cell is two triangles split along the diagonal from (1, 0) to (0, 1), the same split BuildTriangles uses, so this is the height the coarse mesh actually draws here
                        float predicted = fractionX + fractionZ <= 1f
                            ? corner + fractionX * (alongX - corner) + fractionZ * (alongZ - corner)
                            : opposite + (1f - fractionX) * (alongZ - opposite) + (1f - fractionZ) * (alongX - opposite);
                        worst = Mathf.Max(worst, Mathf.Abs(chunkHeights[z * verticesPerSide + x] - predicted));
                    }
                }
                chunkErrors[chunkIndex * LodCount + level] = worst;
            }
        }

        // a crack can be as tall as the coarser neighbour's error, so the skirt reaches past the worst coarsest-level error of this chunk and the four around it
        float SkirtDepth(int chunkX, int chunkZ, int chunksPerSide)
        {
            float deepest = 0f;
            for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                for (int offsetX = -1; offsetX <= 1; offsetX++)
                {
                    if (offsetX != 0 && offsetZ != 0)
                        continue;
                    int neighbourX = chunkX + offsetX;
                    int neighbourZ = chunkZ + offsetZ;
                    if (neighbourX < 0 || neighbourZ < 0 || neighbourX >= chunksPerSide || neighbourZ >= chunksPerSide)
                        continue;
                    deepest = Mathf.Max(deepest, chunkErrors[(neighbourZ * chunksPerSide + neighbourX) * LodCount + LodCount - 1]);
                }
            }
            // the margin covers cracks the vertex-only error measurement can underestimate
            return deepest + 0.5f;
        }

        void BuildGIHeightmap()
        {
            int resolution = Mathf.Min(GIHeightmapResolution, builtData.Resolution);
            // both sizes are 2^n + 1, so the stride between kept samples is a whole number and every texel lands on a real height sample
            int step = (builtData.Resolution - 1) / (resolution - 1);
            FillHeightmap(ref giHeightmap, step, resolution, "GI Heightmap");
        }

        void BuildSurfaceHeightmap()
        {
            // one texel per finest-mesh vertex, so bilinear filtering differs from the drawn triangles only by each cell's twist
            int step = EffectiveStride();
            int resolution = (builtData.Resolution - 1) / step + 1;
            FillHeightmap(ref surfaceHeightmap, step, resolution, "Surface Heightmap");
        }

        void FillHeightmap(ref Texture2D texture, int step, int resolution, string label)
        {
            if (texture == null || texture.width != resolution)
            {
                DestroyOwned(texture);
                // linear: these are metres, not colours, so no sRGB curve may touch them
                texture = new Texture2D(resolution, resolution, TextureFormat.RFloat, false, true)
                {
                    name = $"{name} {label}",
                    hideFlags = HideFlags.DontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
            }

            var heights = new float[resolution * resolution];
            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                    heights[z * resolution + x] = builtData.Height(x * step, z * step);
            }
            texture.SetPixelData(heights, 0);
            texture.Apply(false, false);
        }

        void UpdateLevelMesh(int meshIndex, int chunkX, int chunkZ, int stride, int level, float skirtDepth)
        {
            int cells = ChunkCells >> level;
            int verticesPerSide = cells + 1;
            // samples between neighbouring vertices at this level
            int step = stride << level;
            Vector3[] positions = levelPositions[level];
            Vector3[] normals = levelNormals[level];
            Vector2[] uvs = levelUVs[level];
            float gridToUV = 1f / (data.Resolution - 1);

            float spacing = data.Spacing;
            // the terrain is centred on the transform, so local positions run from -size/2 to +size/2
            float halfSize = data.Size * 0.5f;
            int originX = chunkX * ChunkCells * stride;
            int originZ = chunkZ * ChunkCells * stride;

            for (int z = 0; z < verticesPerSide; z++)
            {
                for (int x = 0; x < verticesPerSide; x++)
                {
                    int i = z * verticesPerSide + x;
                    int gridX = originX + x * step;
                    int gridZ = originZ + z * step;
                    positions[i] = new Vector3(gridX * spacing - halfSize, data.Height(gridX, gridZ), gridZ * spacing - halfSize);
                    // slope over this level's own vertex spacing, so the shading matches the coarser shape it draws instead of detail it can't show
                    normals[i] = data.Normal(gridX, gridZ, step);
                    // 0-1 across the whole terrain, not the chunk: URP's Surface Cache reads one albedo map per material at each ray hit's uv0, and every chunk shares the material
                    uvs[i] = new Vector2(gridX * gridToUV, gridZ * gridToUV);
                }
            }

            int skirtStart = verticesPerSide * verticesPerSide;
            for (int edge = 0; edge < 4; edge++)
            {
                for (int along = 0; along < verticesPerSide; along++)
                {
                    int source = EdgeVertex(edge, along, cells);
                    int skirt = skirtStart + edge * verticesPerSide + along;
                    positions[skirt] = positions[source] - new Vector3(0f, skirtDepth, 0f);
                    // the edge's own normal, so the skirt lights like the ground it hangs from and reads as more of it through the crack
                    normals[skirt] = normals[source];
                    uvs[skirt] = uvs[source];
                }
            }

            Mesh mesh = meshes[meshIndex];
            // indices must point at vertices that already exist, so a new mesh gets its triangles after its first vertex upload
            bool needsTriangles = mesh.vertexCount == 0;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            if (needsTriangles)
                mesh.SetTriangles(levelTriangles[level], 0);
            mesh.RecalculateBounds();
        }

        void UpdateChunkObjects(int chunkIndex)
        {
            GameObject chunk = chunks[chunkIndex];
            chunk.layer = gameObject.layer;
            for (int level = 0; level < LodCount; level++)
            {
                MeshRenderer levelRenderer = renderers[chunkIndex * LodCount + level];
                levelRenderer.gameObject.layer = gameObject.layer;
                levelRenderer.sharedMaterial = runtimeMaterial;
                if (level > 0)
                    levelRenderer.renderingLayerMask = coarseLevelLayers;
            }

            // physics doesn't change with the camera, so the collider always uses the finest level
            GameObject finest = renderers[chunkIndex * LodCount].gameObject;
            MeshCollider meshCollider = finest.GetComponent<MeshCollider>();
            if (generateColliders)
            {
                if (meshCollider == null)
                    meshCollider = finest.AddComponent<MeshCollider>();
                // a collider cooks its mesh when assigned, so clearing first forces a recook of the rewritten vertices
                meshCollider.sharedMesh = null;
                meshCollider.sharedMesh = meshes[chunkIndex * LodCount];
            }
            else if (meshCollider != null)
            {
                DestroyOwned(meshCollider);
            }
        }

        // Unity's LODGroup switches on relative screen height: the group's size divided by the view's height at its distance. A level's error in pixels is error x screen height x relative height / size, so the switch to the next level sits where that reaches Pixel Error.
        void ApplyLodThresholds()
        {
            if (chunkErrors == null || chunkErrors.Length != chunks.Count * LodCount)
                return;

            var levels = new LOD[LodCount];
            for (int chunkIndex = 0; chunkIndex < chunks.Count; chunkIndex++)
            {
                LODGroup lodGroup = chunks[chunkIndex].GetComponent<LODGroup>();
                Bounds bounds = meshes[chunkIndex * LodCount].bounds;
                lodGroup.localReferencePoint = bounds.center;
                // the group measures distance to its centre, not its nearest point; sized to the chunk's diagonal, relative height reaches the finest level's cap of 1 out to half a diagonal at a 90 degree field of view, the farthest you can stand from the centre while still on the chunk
                float size = new Vector2(bounds.size.x, bounds.size.z).magnitude;
                lodGroup.size = size;

                float previous = 1f;
                for (int level = 0; level < LodCount; level++)
                {
                    float threshold = 0f;
                    if (level < LodCount - 1)
                    {
                        float nextError = chunkErrors[chunkIndex * LodCount + level + 1];
                        threshold = nextError > 0f ? pixelError * size / (nextError * ReferenceScreenHeight) : 1f;
                        // LODGroup needs strictly falling thresholds; a level that's never needed collapses to a sliver instead
                        threshold = Mathf.Clamp(threshold, (LodCount - 1 - level) * 1e-5f, previous - 1e-5f);
                    }
                    levels[level] = new LOD(threshold, new Renderer[] { renderers[chunkIndex * LodCount + level] });
                    previous = threshold;
                }
                lodGroup.SetLODs(levels);
            }
        }

        void DestroyChunks()
        {
            foreach (GameObject chunk in chunks)
                DestroyOwned(chunk);
            foreach (Mesh mesh in meshes)
                DestroyOwned(mesh);
            chunks.Clear();
            meshes.Clear();
            renderers.Clear();
            chunkErrors = null;
        }

        static void DestroyOwned(Object target)
        {
            if (target == null)
                return;
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }
    }
}
