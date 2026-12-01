using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.World
{
    // small rigid meshes scattered on the terrain near the camera: hashed world-space cells in a camera-snapped window, placed on the GPU and drawn with one indirect draw per layer per camera
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Clutter")]
    public class SagaClutter : MonoBehaviour
    {
        // matches SagaClutterInstance in ClutterInput.hlsl and ClutterPlacement.compute field for field, so every stage reads the same bytes
        [StructLayout(LayoutKind.Sequential)]
        struct ClutterInstance
        {
            public Vector3 position;
            public float yaw;
            public Vector3 up;
            public float scale;
        }

        static readonly int InstancesId = Shader.PropertyToID("_ClutterInstances");
        static readonly int AppendId = Shader.PropertyToID("_ClutterInstancesAppend");
        static readonly int HeightmapId = Shader.PropertyToID("_ClutterHeightmap");
        static readonly int HeightmapTexelSizeId = Shader.PropertyToID("_ClutterHeightmapTexelSize");
        static readonly int TerrainBoundsId = Shader.PropertyToID("_ClutterTerrainBounds");
        static readonly int WindowOriginId = Shader.PropertyToID("_ClutterWindowOrigin");
        static readonly int WindowCellsId = Shader.PropertyToID("_ClutterWindowCells");
        static readonly int CellSizeId = Shader.PropertyToID("_ClutterCellSize");
        static readonly int DensityId = Shader.PropertyToID("_ClutterDensity");
        static readonly int ScaleRangeId = Shader.PropertyToID("_ClutterScaleRange");
        static readonly int SeedId = Shader.PropertyToID("_ClutterSeed");
        static readonly int CameraXZId = Shader.PropertyToID("_ClutterCameraXZ");
        static readonly int RadiusId = Shader.PropertyToID("_ClutterRadius");
        static readonly int FadeStartId = Shader.PropertyToID("_ClutterFadeStart");
        static readonly int FrustumPlanesId = Shader.PropertyToID("_ClutterFrustumPlanes");
        static readonly int ShadowReachId = Shader.PropertyToID("_ClutterShadowReach");
        static readonly int BoundingRadiusId = Shader.PropertyToID("_ClutterBoundingRadius");
        static readonly int AlignToGroundId = Shader.PropertyToID("_ClutterAlignToGround");
        static readonly int EmbedDepthId = Shader.PropertyToID("_ClutterEmbedDepth");
        static readonly int BandStartHeightId = Shader.PropertyToID("_ClutterBandStartHeight");
        static readonly int BandTransitionWidthId = Shader.PropertyToID("_ClutterBandTransitionWidth");
        static readonly int BandEdgeNoiseId = Shader.PropertyToID("_ClutterBandEdgeNoise");
        static readonly int BandEdgeNoiseScaleId = Shader.PropertyToID("_ClutterBandEdgeNoiseScale");
        static readonly int LayerCountId = Shader.PropertyToID("_ClutterLayerCount");
        static readonly int LayerDensityId = Shader.PropertyToID("_ClutterLayerDensity");
        static readonly int PaintMapId = Shader.PropertyToID("_ClutterPaintMap");
        static readonly int PaintMapTexelSizeId = Shader.PropertyToID("_ClutterPaintMapTexelSize");
        static readonly int PaintSlotMaskId = Shader.PropertyToID("_ClutterPaintSlotMask");
        static readonly int PaintDensityId = Shader.PropertyToID("_ClutterPaintDensity");
        static readonly int PaintNoiseId = Shader.PropertyToID("_ClutterPaintNoise");
        static readonly int PaintNoiseScaleId = Shader.PropertyToID("_ClutterPaintNoiseScale");
        static readonly int SlopeCosFullId = Shader.PropertyToID("_ClutterSlopeCosFull");
        static readonly int SlopeCosBareId = Shader.PropertyToID("_ClutterSlopeCosBare");
        static readonly int HollowRadiusId = Shader.PropertyToID("_ClutterHollowRadius");
        static readonly int HollowDepthId = Shader.PropertyToID("_ClutterHollowDepth");
        static readonly int CrestHollowDensityId = Shader.PropertyToID("_ClutterCrestHollowDensity");

        static readonly Plane[] FrustumPlanes = new Plane[6];
        static readonly Vector4[] FrustumPlaneVectors = new Vector4[6];

        // one mesh at one spacing; pebbles every 30 cm and a rare large stone every few metres are two layers, so neither pays for the other's grid
        [System.Serializable]
        public class Layer
        {
            [Tooltip("Takes priority over Mesh and Material. Its LOD0 renderer (or first MeshRenderer) gives the mesh, baked with the root's rotation and scale (only its position is dropped), and submesh 0's material, cloned onto Saga/Clutter. Colliders, scripts and other renderers are ignored. In a build, a mesh that needs baking (rotated or scaled root, or mesh on a child) needs Read/Write enabled.")]
            public GameObject prefab;

            [Tooltip("Used when Prefab is empty. Pivot at the base, +Y up. Pivot-to-farthest-vertex sets the culling radius.")]
            public Mesh mesh;

            [Tooltip("Used when Prefab is empty. A Saga/Clutter material. Other shaders don't read _ClutterInstances, so every pebble would draw at the same spot.")]
            public Material material;

            [Tooltip("Metres per cell; at most one pebble per cell. Buffer memory and placement threads grow with the inverse square.")]
            [Min(0.05f)] public float cellSize = 0.4f;

            [Tooltip("Share of cells that get a pebble where the ground allows full density.")]
            [Range(0f, 1f)] public float density = 0.5f;

            [Tooltip("How many pebbles each terrain layer grows, X = layer 0 (lowest band) to W = layer 3. 0 is bare, 1 is full.")]
            public Vector4 layerDensity = Vector4.one;

            [Tooltip("How many pebbles each terrain paint slot grows, X = slot 1, Y = slot 2. Painted ground replaces the bands' density with its own.")]
            public Vector2 paintDensity = Vector2.one;

            [Tooltip("Slope in degrees where pebbles start thinning.")]
            [Range(0f, 90f)] public float slopeFull = 35f;

            [Tooltip("Slope in degrees where pebbles are gone.")]
            [Range(0f, 90f)] public float slopeBare = 55f;

            [Tooltip("Metres from each spot to the ring of ground it's compared against. Sets the size of hollow that counts: small finds dips, large finds gully floors. Below about two heightmap texels it sees nothing, since bilinear sampling is flat between texels.")]
            [Min(0.1f)] public float hollowRadius = 2f;

            [Tooltip("Metres a spot sits below (or above) its ring where Hollow Density (or Crest Density) applies in full.")]
            [Min(0.01f)] public float hollowDepth = 0.3f;

            [Tooltip("Density multiplier on crests and knolls. 1 ignores them.")]
            [Range(0f, 1f)] public float crestDensity = 1f;

            [Tooltip("Density multiplier in hollows and gullies. Above 1 needs Density below 1 for headroom, since a cell can't hold more than one.")]
            [Min(0f)] public float hollowDensity = 1f;

            [Tooltip("Smallest and largest scale. Keep the smallest above 0: the shader divides by it.")]
            public Vector2 scaleRange = new Vector2(0.6f, 1.4f);

            [Tooltip("0 stands the mesh upright, 1 lays it along the terrain normal. Rocks want 1.")]
            [Range(0f, 1f)] public float alignToGround = 1f;

            [Tooltip("Metres at scale 1 the pivot sinks into the ground, so bumps under the footprint don't leave an edge floating.")]
            [Min(0f)] public float embedDepth = 0.01f;

            [Tooltip("Feeds the cell hash. Two layers with the same seed and cell size put their meshes in the same spots.")]
            public int seed = 1;

            [Tooltip("Off by default: a pebble's shadow is a couple of cascade texels, which shimmers and costs a second draw per cascade.")]
            public ShadowCastingMode castShadows = ShadowCastingMode.Off;
        }

        [Tooltip("ClutterPlacement.compute.")]
        [SerializeField] ComputeShader placement;

        [Tooltip("Saga/Clutter. A prefab's material is cloned onto it, since other shaders don't read _ClutterInstances. Referenced here because Shader.Find misses shaders nothing else references in a build.")]
        [SerializeField] Shader clutterShader;

        [Tooltip("The terrain whose surface heightmap the pebbles are placed on.")]
        [SerializeField] SagaTerrain terrain;

        [Tooltip("Metres from the camera to the window's edge. Shared by every layer.")]
        [Min(1f)] [SerializeField] float windowHalfWidth = 12f;

        [Tooltip("Metres over which pebbles shrink to nothing at the window's edge.")]
        [Min(0f)] [SerializeField] float edgeFade = 3f;

        [SerializeField] List<Layer> layers = new List<Layer> { new Layer() };

        sealed class LayerBuffers
        {
            public GraphicsBuffer instances;
            public GraphicsBuffer arguments;
            public readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            public int capacity;
            public Mesh uploadedMesh;
            public uint uploadedIndexCount;

            public void Release()
            {
                instances?.Release();
                arguments?.Release();
                instances = null;
                arguments = null;
                capacity = 0;
                uploadedMesh = null;
            }
        }

        // the Scene and Game views each need their own window, count and draw, per layer
        readonly Dictionary<Camera, List<LayerBuffers>> cameraBuffers = new Dictionary<Camera, List<LayerBuffers>>();

        // what a layer's prefab resolved to, built once and never saved; a failed resolve is kept too, so a bad prefab doesn't retry and warn every frame
        sealed class ResolvedPrefab
        {
            public GameObject source;
            public Shader shader;
            public Mesh mesh;
            public Material material;
            public bool ownsMesh;
            public bool ownsMaterial;

            public void Release()
            {
                if (ownsMesh) DestroyOwned(mesh);
                if (ownsMaterial) DestroyOwned(material);
                mesh = null;
                material = null;
                ownsMesh = false;
                ownsMaterial = false;
                source = null;
            }
        }

        // indexed like layers
        readonly List<ResolvedPrefab> resolvedPrefabs = new List<ResolvedPrefab>();
        // set by OnValidate, which can't destroy objects safely; the next draw releases and rebuilds instead
        bool prefabsDirty;

        // drawn per camera as it starts rendering: edit-mode Update doesn't run on every Scene view repaint, so a draw queued there would blink in and out
        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            // editing the prefab asset fires nothing here, so re-enabling the component is the way to pick those edits up
            prefabsDirty = true;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            foreach (List<LayerBuffers> perLayer in cameraBuffers.Values)
                foreach (LayerBuffers buffers in perLayer)
                    buffers.Release();
            cameraBuffers.Clear();
            ReleasePrefabs();
        }

        void OnValidate()
        {
            prefabsDirty = true;
        }

        void ReleasePrefabs()
        {
            foreach (ResolvedPrefab resolved in resolvedPrefabs)
                resolved.Release();
            resolvedPrefabs.Clear();
        }

        static void DestroyOwned(Object owned)
        {
            if (owned == null)
                return;
            if (Application.isPlaying)
                Destroy(owned);
            else
                DestroyImmediate(owned);
        }

        bool TryGetDrawable(int index, Layer layer, out Mesh mesh, out Material material)
        {
            mesh = null;
            material = null;
            if (layer == null)
                return false;
            if (layer.prefab == null)
            {
                mesh = layer.mesh;
                material = layer.material;
                return mesh != null && material != null;
            }

            while (resolvedPrefabs.Count <= index)
                resolvedPrefabs.Add(new ResolvedPrefab());
            ResolvedPrefab resolved = resolvedPrefabs[index];
            // the shader too: assigning Saga/Clutter after a failed resolve should retry it
            if (resolved.source != layer.prefab || resolved.shader != clutterShader)
            {
                resolved.Release();
                resolved.source = layer.prefab;
                resolved.shader = clutterShader;
                ResolvePrefab(layer.prefab, clutterShader, resolved);
            }
            mesh = resolved.mesh;
            material = resolved.material;
            return mesh != null && material != null;
        }

        static void ResolvePrefab(GameObject prefab, Shader shader, ResolvedPrefab resolved)
        {
            Renderer renderer = null;
            LODGroup lodGroup = prefab.GetComponentInChildren<LODGroup>();
            if (lodGroup != null)
            {
                LOD[] lods = lodGroup.GetLODs();
                // child order doesn't follow LOD order, so the first MeshRenderer found could be a low-detail one
                if (lods.Length > 0 && lods[0].renderers.Length > 0)
                    renderer = lods[0].renderers[0];
            }
            if (renderer == null)
                renderer = prefab.GetComponentInChildren<MeshRenderer>();

            MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null || renderer.sharedMaterial == null)
            {
                Debug.LogWarning($"Saga Clutter: prefab '{prefab.name}' has no MeshRenderer with a mesh and material.", prefab);
                return;
            }

            Material source = renderer.sharedMaterial;
            if (source.shader != shader && shader == null)
            {
                Debug.LogWarning($"Saga Clutter: prefab '{prefab.name}' uses '{source.shader.name}', and no Clutter Shader is assigned to clone it onto.", prefab);
                return;
            }

            Transform root = prefab.transform;
            // only the root's position is placement's to replace; its rotation and scale are how the asset was authored, e.g. Blender's -90° X and ×100
            bool alreadyPivotSpace = filter.transform == root && root.localRotation == Quaternion.identity && root.localScale == Vector3.one;
            if (alreadyPivotSpace)
            {
                resolved.mesh = filter.sharedMesh;
            }
            else
            {
                // CombineMeshes reads the vertices on the CPU, which a build only keeps for meshes imported with Read/Write; the editor always has them
                if (!filter.sharedMesh.isReadable && !Application.isEditor)
                {
                    Debug.LogWarning($"Saga Clutter: prefab '{prefab.name}' has a rotated or scaled root, or its mesh on a child; enable Read/Write on '{filter.sharedMesh.name}' so it can be baked, or apply transforms before export.", prefab);
                    return;
                }
                // x + (-x) is exactly 0 in float, so the translation cancels cleanly and leaves the root's rotation and scale
                Matrix4x4 meshToPivot = Matrix4x4.Translate(-root.position) * filter.transform.localToWorldMatrix;
                var baked = new Mesh { name = filter.sharedMesh.name + " (Clutter)", hideFlags = HideFlags.DontSave };
                // CombineMeshes carries normals and tangents through the matrix too, which hand-transforming vertices would miss
                baked.CombineMeshes(new[] { new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = 0, transform = meshToPivot } }, true, true);
                resolved.mesh = baked;
                resolved.ownsMesh = true;
            }

            if (source.shader == shader)
            {
                resolved.material = source;
            }
            else
            {
                // matching property names survive the shader swap, so the prefab's textures and colour carry over
                resolved.material = new Material(source) { shader = shader, name = source.name + " (Clutter)", hideFlags = HideFlags.DontSave };
                resolved.ownsMaterial = true;
            }
        }

        // immediate calls, not a command buffer: each is queued the moment it's made, and URP records this camera's passes only after this returns, so the GPU sees reset, dispatch, copy, then the draw
        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            // material previews and reflection probes would each place and draw a window of pebbles
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)
                return;
            if (placement == null || terrain == null || layers == null || layers.Count == 0)
                return;
            // fetched every frame: a terrain rebuild at a new resolution replaces the texture
            if (!terrain.TryGetSurfaceHeightmap(out Texture2D heightmap, out Vector4 terrainBounds))
                return;
            if (!terrain.TryGetBands(out SagaTerrain.Bands bands))
                return;

            int kernel = placement.FindKernel("Place");
            Vector3 cameraPosition = camera.transform.position;

            // terrain and camera inputs are the same for every layer, so they're set once; a compute shader keeps its values until overwritten, and each Dispatch reads them as they stand
            placement.SetTexture(kernel, HeightmapId, heightmap);
            placement.SetVector(HeightmapTexelSizeId, new Vector4(1f / heightmap.width, 1f / heightmap.height, heightmap.width, heightmap.height));
            placement.SetVector(TerrainBoundsId, terrainBounds);

            placement.SetVector(BandStartHeightId, bands.startHeight);
            placement.SetVector(BandTransitionWidthId, bands.transitionWidth);
            placement.SetVector(BandEdgeNoiseId, bands.edgeNoise);
            placement.SetVector(BandEdgeNoiseScaleId, bands.edgeNoiseScale);
            placement.SetInt(LayerCountId, bands.layerCount);
            // fetched every frame: the terrain creates its paint map on the first stroke
            Texture paintMap = terrain.PaintMap;
            placement.SetTexture(kernel, PaintMapId, paintMap);
            placement.SetVector(PaintMapTexelSizeId, new Vector4(1f / paintMap.width, 1f / paintMap.height, paintMap.width, paintMap.height));
            placement.SetVector(PaintSlotMaskId, new Vector2(terrain.PaintSlotInUse(0) ? 1f : 0f, terrain.PaintSlotInUse(1) ? 1f : 0f));
            placement.SetVector(PaintNoiseId, bands.paintNoise);
            placement.SetVector(PaintNoiseScaleId, bands.paintNoiseScale);

            placement.SetVector(CameraXZId, new Vector2(cameraPosition.x, cameraPosition.z));
            placement.SetFloat(RadiusId, windowHalfWidth);
            placement.SetFloat(FadeStartId, windowHalfWidth - edgeFade);

            GeometryUtility.CalculateFrustumPlanes(camera, FrustumPlanes);
            for (int i = 0; i < 6; i++)
            {
                Vector3 normal = FrustumPlanes[i].normal;
                FrustumPlaneVectors[i] = new Vector4(normal.x, normal.y, normal.z, FrustumPlanes[i].distance);
            }
            placement.SetVectorArray(FrustumPlanesId, FrustumPlaneVectors);

            if (prefabsDirty)
            {
                ReleasePrefabs();
                prefabsDirty = false;
            }

            List<LayerBuffers> perLayer = GetLayerBuffers(camera);
            for (int i = 0; i < layers.Count; i++)
            {
                if (TryGetDrawable(i, layers[i], out Mesh mesh, out Material material))
                    PlaceAndDraw(camera, kernel, cameraPosition, layers[i], mesh, material, perLayer[i]);
            }
        }

        void PlaceAndDraw(Camera camera, int kernel, Vector3 cameraPosition, Layer layer, Mesh mesh, Material material, LayerBuffers buffers)
        {
            if (mesh.vertexCount == 0)
                return;

            int cells = Mathf.CeilToInt(windowHalfWidth * 2f / layer.cellSize);
            PrepareBuffers(buffers, cells * cells, mesh);

            // floor, not a cast: truncation sends -0.3 and +0.3 to the same cell, making cell 0 twice as wide
            int originX = Mathf.FloorToInt(cameraPosition.x / layer.cellSize) - cells / 2;
            int originZ = Mathf.FloorToInt(cameraPosition.z / layer.cellSize) - cells / 2;

            buffers.instances.SetCounterValue(0);
            placement.SetBuffer(kernel, AppendId, buffers.instances);
            placement.SetInts(WindowOriginId, originX, originZ);
            placement.SetInt(WindowCellsId, cells);
            placement.SetFloat(CellSizeId, layer.cellSize);
            placement.SetFloat(DensityId, layer.density);
            placement.SetVector(ScaleRangeId, layer.scaleRange);
            placement.SetInt(SeedId, layer.seed);
            placement.SetVector(LayerDensityId, layer.layerDensity);
            placement.SetVector(PaintDensityId, layer.paintDensity);
            placement.SetFloat(AlignToGroundId, layer.alignToGround);
            placement.SetFloat(EmbedDepthId, layer.embedDepth);

            // smoothstep divides by the gap between its edges, so equal angles would give NaN density
            float bareAngle = Mathf.Max(layer.slopeBare, layer.slopeFull + 0.1f);
            placement.SetFloat(SlopeCosFullId, Mathf.Cos(layer.slopeFull * Mathf.Deg2Rad));
            placement.SetFloat(SlopeCosBareId, Mathf.Cos(bareAngle * Mathf.Deg2Rad));

            placement.SetFloat(HollowRadiusId, layer.hollowRadius);
            placement.SetFloat(HollowDepthId, layer.hollowDepth);
            placement.SetVector(CrestHollowDensityId, new Vector2(layer.crestDensity, layer.hollowDensity));

            Bounds meshBounds = mesh.bounds;
            // a sphere around the pivot that holds the bounds box in any rotation, since a tilted, yawed pebble can point any corner anywhere
            float boundingRadius = meshBounds.center.magnitude + meshBounds.extents.magnitude;
            placement.SetFloat(BoundingRadiusId, boundingRadius);

            Vector3 shadowReach = Vector3.zero;
            Light sun = RenderSettings.sun;
            if (sun != null && layer.castShadows != ShadowCastingMode.Off)
            {
                Vector3 rayDirection = sun.transform.forward;
                // a top at height h travels h / sin(elevation) along the ray to the ground; floored so a setting sun can't stretch it without bound
                float sinElevation = Mathf.Max(-rayDirection.y, 0.1f);
                shadowReach = rayDirection * (meshBounds.max.y * layer.scaleRange.y / sinElevation);
            }
            placement.SetVector(ShadowReachId, shadowReach);

            // 8x8 threads per group, rounded up; the kernel discards the overhang
            int groups = (cells + 7) / 8;
            placement.Dispatch(kernel, groups, groups, 1);
            // instanceCount is the args' second uint, so the counter lands 4 bytes in
            GraphicsBuffer.CopyCount(buffers.instances, buffers.arguments, sizeof(uint));

            // the camera stands inside this box, so the view never culls it; the height only has to keep shadow-caster culling from rejecting hills in the window
            float horizontalReach = windowHalfWidth + boundingRadius * layer.scaleRange.y + 1f;
            var drawBounds = new Bounds(cameraPosition, new Vector3(horizontalReach * 2f, 1000f, horizontalReach * 2f));

            var renderParams = new RenderParams(material)
            {
                camera = camera,
                worldBounds = drawBounds,
                matProps = buffers.properties,
                shadowCastingMode = layer.castShadows,
                receiveShadows = true,
                layer = gameObject.layer,
                // pebbles don't move, so motion vectors reprojected from depth are exact and the per-object pass would only cost time
                motionVectorMode = MotionVectorGenerationMode.Camera,
            };
            Graphics.RenderMeshIndirect(renderParams, mesh, buffers.arguments);
        }

        List<LayerBuffers> GetLayerBuffers(Camera camera)
        {
            if (!cameraBuffers.TryGetValue(camera, out List<LayerBuffers> perLayer))
            {
                perLayer = new List<LayerBuffers>();
                cameraBuffers.Add(camera, perLayer);
            }
            while (perLayer.Count < layers.Count)
                perLayer.Add(new LayerBuffers());
            // a layer removed in the inspector leaves its buffers behind otherwise
            while (perLayer.Count > layers.Count)
            {
                perLayer[perLayer.Count - 1].Release();
                perLayer.RemoveAt(perLayer.Count - 1);
            }
            return perLayer;
        }

        static void PrepareBuffers(LayerBuffers buffers, int capacity, Mesh mesh)
        {
            // one pebble per cell at most, so a buffer the size of the window can't overflow
            if (buffers.capacity != capacity)
            {
                buffers.instances?.Release();
                buffers.instances = new GraphicsBuffer(GraphicsBuffer.Target.Append, capacity, Marshal.SizeOf<ClutterInstance>());
                buffers.properties.SetBuffer(InstancesId, buffers.instances);
                buffers.capacity = capacity;
            }
            if (buffers.arguments == null)
                buffers.arguments = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawIndexedArgs.size);

            // the mesh too: swapping to a different mesh with the same index count still moves its start index and base vertex
            uint indexCount = mesh.GetIndexCount(0);
            if (mesh != buffers.uploadedMesh || indexCount != buffers.uploadedIndexCount)
            {
                var arguments = new GraphicsBuffer.IndirectDrawIndexedArgs[1];
                arguments[0].indexCountPerInstance = indexCount;
                arguments[0].startIndex = mesh.GetIndexStart(0);
                arguments[0].baseVertexIndex = mesh.GetBaseVertex(0);
                // instanceCount goes in as 0 and CopyCount overwrites it after each dispatch
                buffers.arguments.SetData(arguments);
                buffers.uploadedMesh = mesh;
                buffers.uploadedIndexCount = indexCount;
            }
        }
    }
}
