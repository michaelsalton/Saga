using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.World
{
    // phase 2 of the grass brief: hashed world-space cells in a camera-snapped window, placed on the GPU and drawn with one indirect draw per camera
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Grass")]
    public class SagaGrass : MonoBehaviour
    {
        // matches SagaGrassInstance in GrassInput.hlsl and GrassPlacement.compute field for field, so every stage reads the same bytes
        [StructLayout(LayoutKind.Sequential)]
        struct GrassInstance
        {
            public Vector3 position;
            public float yaw;
            public float scale;
            public Vector2 terrainGradient;
            public float height;
        }

        static readonly int InstancesId = Shader.PropertyToID("_GrassInstances");
        static readonly int ClumpHeightId = Shader.PropertyToID("_GrassClumpHeight");
        static readonly int CameraPositionId = Shader.PropertyToID("_GrassCameraPosition");
        static readonly int PreviousCameraPositionId = Shader.PropertyToID("_GrassCameraPositionPrevious");
        static readonly int AppendId = Shader.PropertyToID("_GrassInstancesAppend");
        static readonly int HeightmapId = Shader.PropertyToID("_GrassHeightmap");
        static readonly int HeightmapTexelSizeId = Shader.PropertyToID("_GrassHeightmapTexelSize");
        static readonly int TerrainBoundsId = Shader.PropertyToID("_GrassTerrainBounds");
        static readonly int WindowOriginId = Shader.PropertyToID("_GrassWindowOrigin");
        static readonly int WindowCellsId = Shader.PropertyToID("_GrassWindowCells");
        static readonly int CellSizeId = Shader.PropertyToID("_GrassCellSize");
        static readonly int DensityId = Shader.PropertyToID("_GrassDensity");
        static readonly int ScaleRangeId = Shader.PropertyToID("_GrassScaleRange");
        static readonly int SeedId = Shader.PropertyToID("_GrassSeed");
        static readonly int FrustumPlanesId = Shader.PropertyToID("_GrassFrustumPlanes");
        static readonly int ShadowReachId = Shader.PropertyToID("_GrassShadowReach");
        static readonly int ClumpRadiusId = Shader.PropertyToID("_GrassClumpRadius");
        static readonly int BandStartHeightId = Shader.PropertyToID("_GrassBandStartHeight");
        static readonly int BandTransitionWidthId = Shader.PropertyToID("_GrassBandTransitionWidth");
        static readonly int BandEdgeNoiseId = Shader.PropertyToID("_GrassBandEdgeNoise");
        static readonly int BandEdgeNoiseScaleId = Shader.PropertyToID("_GrassBandEdgeNoiseScale");
        static readonly int LayerCountId = Shader.PropertyToID("_GrassLayerCount");
        static readonly int LayerDensityId = Shader.PropertyToID("_GrassLayerDensity");
        static readonly int PaintMapId = Shader.PropertyToID("_GrassPaintMap");
        static readonly int PaintMapTexelSizeId = Shader.PropertyToID("_GrassPaintMapTexelSize");
        static readonly int PaintSlotMaskId = Shader.PropertyToID("_GrassPaintSlotMask");
        static readonly int PaintDensityId = Shader.PropertyToID("_GrassPaintDensity");
        static readonly int PaintNoiseId = Shader.PropertyToID("_GrassPaintNoise");
        static readonly int PaintNoiseScaleId = Shader.PropertyToID("_GrassPaintNoiseScale");
        static readonly int PaintScaleId = Shader.PropertyToID("_GrassPaintScale");
        static readonly int PaintFlattenId = Shader.PropertyToID("_GrassPaintFlatten");
        static readonly int CameraXZId = Shader.PropertyToID("_GrassCameraXZ");
        static readonly int RadiusId = Shader.PropertyToID("_GrassRadius");
        static readonly int FadeStartId = Shader.PropertyToID("_GrassFadeStart");
        static readonly int SlopeCosFullId = Shader.PropertyToID("_GrassSlopeCosFull");
        static readonly int SlopeCosBareId = Shader.PropertyToID("_GrassSlopeCosBare");
        static readonly int WaterHeightId = Shader.PropertyToID("_GrassWaterHeight");
        static readonly int OceanShoreId = Shader.PropertyToID("_GrassOceanShore");
        static readonly int PondShoreId = Shader.PropertyToID("_GrassPondShore");
        static readonly int PondBoundsId = Shader.PropertyToID("_GrassPondBounds");
        static readonly int PondHeightsId = Shader.PropertyToID("_GrassPondHeights");
        static readonly int PondCountId = Shader.PropertyToID("_GrassPondCount");

        // must match SAGA_GRASS_MAX_PONDS in GrassPlacement.compute
        const int MaxPonds = 8;
        static readonly Vector4[] PondBounds = new Vector4[MaxPonds];
        static readonly Vector4[] PondHeights = new Vector4[MaxPonds];

        static readonly Plane[] FrustumPlanes = new Plane[6];
        static readonly Vector4[] FrustumPlaneVectors = new Vector4[6];

        [Tooltip("The clump drawn at every placed cell.")]
        [SerializeField] GrassClumpProfile clump;

        [Tooltip("A Saga/Grass material. Other shaders don't read _GrassInstances, so every clump would draw at the same spot.")]
        [SerializeField] Material material;

        [Tooltip("GrassPlacement.compute.")]
        [SerializeField] ComputeShader placement;

        [Tooltip("The terrain whose surface heightmap the roots are placed on.")]
        [SerializeField] SagaTerrain terrain;

        [Tooltip("Metres from the camera to the window's edge. Buffer memory grows with its square.")]
        [Min(1f)] [SerializeField] float windowHalfWidth = 20f;

        [Tooltip("Metres over which clumps shrink to nothing at the window's edge.")]
        [Min(0f)] [SerializeField] float edgeFade = 5f;

        [Tooltip("Metres per cell; at most one clump per cell.")]
        [Min(0.1f)] [SerializeField] float cellSize = 0.5f;

        [Tooltip("Share of cells that grow a clump where the ground is fully grassy.")]
        [Range(0f, 1f)] [SerializeField] float density = 1f;

        [Tooltip("How much grass each terrain layer grows, X = layer 0 (lowest band) to W = layer 3. 0 is bare, 1 is full. Inside a band transition the two layers' values blend.")]
        [SerializeField] Vector4 layerDensity = Vector4.one;

        [Tooltip("How much grass each terrain paint slot grows, X = slot 1, Y = slot 2. 0 is bare, 1 is full. Painted ground takes its share away from the bands beneath it.")]
        [SerializeField] Vector2 paintDensity = Vector2.zero;

        [Tooltip("Clump size on each paint slot, X = slot 1, Y = slot 2, as a share of normal. Below 1 reads as trodden grass along paths.")]
        [SerializeField] Vector2 paintScale = new Vector2(0.75f, 0.6f);

        [Tooltip("How far each paint slot presses clumps down, X = slot 1, Y = slot 2. 0 leaves them standing, 1 squashes them flat. Unlike Paint Scale, only the height shrinks, so trodden tufts spread low instead of just getting smaller.")]
        [SerializeField] Vector2 paintFlatten = new Vector2(0.35f, 0.5f);

        [Tooltip("Slope in degrees where grass starts thinning.")]
        [Range(0f, 90f)] [SerializeField] float slopeFull = 30f;

        [Tooltip("Slope in degrees where grass is gone.")]
        [Range(0f, 90f)] [SerializeField] float slopeBare = 45f;

        [Tooltip("The water object. Its Y is the waterline. Leave empty for no water thinning.")]
        [SerializeField] Transform water;

        [System.Serializable]
        struct ShoreSettings
        {
            [Tooltip("Metres below the grass line over which grass thins and shrinks. For waves, at least their amplitude, so troughs don't show a band of full grass.")]
            [Range(0f, 2f)] public float shoreWidth;
            [Tooltip("Metres above the waterline where grass gives way to beach. Measured in height, so the beach is wide on gentle slopes and narrow on steep ones. Bare sand needs this larger than Shore Width.")]
            [Range(0f, 2f)] public float beachHeight;
            [Tooltip("Share of normal density left once past the ramp.")]
            [Range(0f, 1f)] public float underwaterDensity;
            [Tooltip("Clump scale left once past the ramp. 0 with Underwater Density 0 leaves it bare.")]
            [Range(0f, 1f)] public float minScale;

            // packed in the order ShoreEffect in GrassPlacement.compute reads it
            public Vector4 Packed => new Vector4(shoreWidth, beachHeight, underwaterDensity, minScale);
        }

        [SerializeField] ShoreSettings oceanShore = new ShoreSettings { shoreWidth = 0.5f, beachHeight = 0.3f, underwaterDensity = 0.05f, minScale = 0.3f };

        [SerializeField] ShoreSettings pondShore = new ShoreSettings { shoreWidth = 0.2f, beachHeight = 0.1f, underwaterDensity = 0f, minScale = 0.3f };

        [Tooltip("Pond water renderers, at most 8. Each thins grass inside its XZ bounds, measured from its transform's height. The mesh must be flat at local Y = 0, and should reach past the shore onto ground above the beach line, or the grass ends on a straight line at its edge.")]
        [SerializeField] Renderer[] ponds;

        [Tooltip("Smallest and largest clump scale.")]
        [SerializeField] Vector2 scaleRange = new Vector2(0.8f, 1.2f);

        [Tooltip("Feeds the cell hash. Change it for a different arrangement.")]
        [SerializeField] int seed = 1;

        [SerializeField] ShadowCastingMode castShadows = ShadowCastingMode.On;

        sealed class CameraBuffers
        {
            public GraphicsBuffer instances;
            public GraphicsBuffer arguments;
            public readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            public int capacity;
            // this camera's position at its last draw, for the motion vectors of the grass it parts; per camera because each camera leans the grass away from itself
            public Vector3 previousCameraPosition;
            public bool hasPreviousCameraPosition;
            // the clump mesh is rebuilt in place, so the mesh reference alone can't say the index count changed
            public uint uploadedIndexCount;

            public void Release()
            {
                instances?.Release();
                arguments?.Release();
                instances = null;
                arguments = null;
                capacity = 0;
            }
        }

        // the Scene and Game views each need their own window, count and draw
        readonly Dictionary<Camera, CameraBuffers> cameraBuffers = new Dictionary<Camera, CameraBuffers>();

        // built from the profile, never saved
        Mesh clumpMesh;
        GrassClumpProfile builtProfile;
        int builtVersion;
        // farthest vertex from the root; wind swings vertices around the root at their rest distance, so this bounds every wind state
        float clumpRadius;

        // drawn per camera as it starts rendering: edit-mode Update doesn't run on every Scene view repaint, so a draw queued there would blink in and out
        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            foreach (CameraBuffers buffers in cameraBuffers.Values)
                buffers.Release();
            cameraBuffers.Clear();
            if (clumpMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(clumpMesh);
                else
                    DestroyImmediate(clumpMesh);
                clumpMesh = null;
            }
        }

        Mesh ClumpMesh()
        {
            if (clump == null)
                return null;
            if (clumpMesh == null)
            {
                clumpMesh = new Mesh { name = "Grass Clump", hideFlags = HideFlags.DontSave };
                builtProfile = null;
            }
            // the reference too: two profiles can sit at the same version
            if (builtProfile != clump || builtVersion != clump.Version)
            {
                clump.Build(clumpMesh);
                clumpRadius = 0f;
                // mesh.vertices copies the array, but only on a rebuild
                foreach (Vector3 vertex in clumpMesh.vertices)
                    clumpRadius = Mathf.Max(clumpRadius, vertex.magnitude);
                builtProfile = clump;
                builtVersion = clump.Version;
            }
            return clumpMesh;
        }

        // immediate calls, not a command buffer: each is queued the moment it's made, and URP records this camera's passes only after this returns, so the GPU sees reset, dispatch, copy, then the draw
        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            // material previews and reflection probes would each place and draw a window of grass
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)
                return;
            Mesh mesh = ClumpMesh();
            if (mesh == null || mesh.vertexCount == 0 || material == null || placement == null || terrain == null)
                return;
            // fetched every frame: a terrain rebuild at a new resolution replaces the texture
            if (!terrain.TryGetSurfaceHeightmap(out Texture2D heightmap, out Vector4 terrainBounds))
                return;
            if (!terrain.TryGetBands(out SagaTerrain.Bands bands))
                return;

            int cells = Mathf.CeilToInt(windowHalfWidth * 2f / cellSize);
            CameraBuffers buffers = GetBuffers(camera, cells * cells, mesh);

            Vector3 cameraPosition = camera.transform.position;
            // floor, not a cast: truncation sends -0.3 and +0.3 to the same cell, making cell 0 twice as wide
            int originX = Mathf.FloorToInt(cameraPosition.x / cellSize) - cells / 2;
            int originZ = Mathf.FloorToInt(cameraPosition.z / cellSize) - cells / 2;

            int kernel = placement.FindKernel("Place");
            buffers.instances.SetCounterValue(0);
            placement.SetBuffer(kernel, AppendId, buffers.instances);
            placement.SetTexture(kernel, HeightmapId, heightmap);
            placement.SetVector(HeightmapTexelSizeId, new Vector4(1f / heightmap.width, 1f / heightmap.height, heightmap.width, heightmap.height));
            placement.SetVector(TerrainBoundsId, terrainBounds);
            placement.SetInts(WindowOriginId, originX, originZ);
            placement.SetInt(WindowCellsId, cells);
            placement.SetFloat(CellSizeId, cellSize);
            placement.SetFloat(DensityId, density);
            placement.SetVector(ScaleRangeId, scaleRange);
            placement.SetInt(SeedId, seed);

            placement.SetVector(BandStartHeightId, bands.startHeight);
            placement.SetVector(BandTransitionWidthId, bands.transitionWidth);
            placement.SetVector(BandEdgeNoiseId, bands.edgeNoise);
            placement.SetVector(BandEdgeNoiseScaleId, bands.edgeNoiseScale);
            placement.SetInt(LayerCountId, bands.layerCount);
            placement.SetVector(LayerDensityId, layerDensity);
            // fetched every frame: the terrain creates its paint map on the first stroke
            Texture paintMap = terrain.PaintMap;
            placement.SetTexture(kernel, PaintMapId, paintMap);
            placement.SetVector(PaintMapTexelSizeId, new Vector4(1f / paintMap.width, 1f / paintMap.height, paintMap.width, paintMap.height));
            placement.SetVector(PaintSlotMaskId, new Vector2(terrain.PaintSlotInUse(0) ? 1f : 0f, terrain.PaintSlotInUse(1) ? 1f : 0f));
            placement.SetVector(PaintDensityId, paintDensity);
            placement.SetVector(PaintNoiseId, bands.paintNoise);
            placement.SetVector(PaintNoiseScaleId, bands.paintNoiseScale);
            placement.SetVector(PaintScaleId, paintScale);
            placement.SetVector(PaintFlattenId, paintFlatten);

            // smoothstep divides by the gap between its edges, so equal angles would give NaN density
            float bareAngle = Mathf.Max(slopeBare, slopeFull + 0.1f);
            placement.SetFloat(SlopeCosFullId, Mathf.Cos(slopeFull * Mathf.Deg2Rad));
            placement.SetFloat(SlopeCosBareId, Mathf.Cos(bareAngle * Mathf.Deg2Rad));

            // far below any terrain when there's no water, so every root reads as dry
            placement.SetFloat(WaterHeightId, water != null ? water.position.y : -1e9f);
            placement.SetVector(OceanShoreId, oceanShore.Packed);
            placement.SetVector(PondShoreId, pondShore.Packed);

            int pondCount = 0;
            if (ponds != null)
            {
                foreach (Renderer pond in ponds)
                {
                    if (pond == null || pondCount == MaxPonds)
                        continue;
                    Bounds bounds = pond.bounds;
                    PondBounds[pondCount] = new Vector4(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
                    PondHeights[pondCount] = new Vector4(pond.transform.position.y, 0f, 0f, 0f);
                    pondCount++;
                }
            }
            // the full-length arrays every frame, so the shader always sees all eight slots; the count says how many are live
            placement.SetVectorArray(PondBoundsId, PondBounds);
            placement.SetVectorArray(PondHeightsId, PondHeights);
            placement.SetInt(PondCountId, pondCount);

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
            // the camera lean keeps each vertex's height above its own base, not its distance from the root, so an outer vertex leaning outward can reach up to one clump height past the rest radius
            placement.SetFloat(ClumpRadiusId, clumpRadius + mesh.bounds.max.y);

            Vector3 shadowReach = Vector3.zero;
            Light sun = RenderSettings.sun;
            if (sun != null && castShadows != ShadowCastingMode.Off)
            {
                Vector3 rayDirection = sun.transform.forward;
                // a tip at height h travels h / sin(elevation) along the ray to the ground; floored so a setting sun can't stretch it without bound
                float sinElevation = Mathf.Max(-rayDirection.y, 0.1f);
                shadowReach = rayDirection * (mesh.bounds.max.y * scaleRange.y / sinElevation);
            }
            placement.SetVector(ShadowReachId, shadowReach);

            // 8x8 threads per group, rounded up; the kernel discards the overhang
            int groups = (cells + 7) / 8;
            placement.Dispatch(kernel, groups, groups, 1);
            // instanceCount is the args' second uint, so the counter lands 4 bytes in
            GraphicsBuffer.CopyCount(buffers.instances, buffers.arguments, sizeof(uint));

            Bounds clumpBounds = mesh.bounds;
            // object-space height of the tallest tip, so the shader's 0-1 sway height matches this mesh
            buffers.properties.SetFloat(ClumpHeightId, Mathf.Max(clumpBounds.max.y, 1e-4f));
            // this camera's own position for the near-camera lean; the shadow pass renders from the sun, so it can't rely on the built-in camera position
            buffers.properties.SetVector(CameraPositionId, cameraPosition);
            // the first draw has no past, so it reports no lean motion instead of a jump from the origin
            if (!buffers.hasPreviousCameraPosition) buffers.previousCameraPosition = cameraPosition;
            buffers.properties.SetVector(PreviousCameraPositionId, buffers.previousCameraPosition);
            buffers.previousCameraPosition = cameraPosition;
            buffers.hasPreviousCameraPosition = true;
            // the placement compute's terrain inputs, so each card sinks or lifts to the ground under its own vertices
            buffers.properties.SetTexture(HeightmapId, heightmap);
            buffers.properties.SetVector(HeightmapTexelSizeId, new Vector4(1f / heightmap.width, 1f / heightmap.height, heightmap.width, heightmap.height));
            buffers.properties.SetVector(TerrainBoundsId, terrainBounds);

            // the camera stands inside this box, so the view never culls it; the height only has to keep shadow-caster culling from rejecting hills in the window
            float horizontalReach = windowHalfWidth + Mathf.Max(clumpBounds.extents.x, clumpBounds.extents.z) * scaleRange.y + 1f;
            var drawBounds = new Bounds(cameraPosition, new Vector3(horizontalReach * 2f, 1000f, horizontalReach * 2f));

            var renderParams = new RenderParams(material)
            {
                camera = camera,
                worldBounds = drawBounds,
                matProps = buffers.properties,
                shadowCastingMode = castShadows,
                receiveShadows = true,
                layer = gameObject.layer,
                // per object, so URP runs the shader's MotionVectors pass on this draw; the default covers camera motion only
                motionVectorMode = MotionVectorGenerationMode.Object,
            };
            Graphics.RenderMeshIndirect(renderParams, mesh, buffers.arguments);
        }

        CameraBuffers GetBuffers(Camera camera, int capacity, Mesh mesh)
        {
            if (!cameraBuffers.TryGetValue(camera, out CameraBuffers buffers))
            {
                buffers = new CameraBuffers();
                cameraBuffers.Add(camera, buffers);
            }

            // one clump per cell at most, so a buffer the size of the window can't overflow
            if (buffers.capacity != capacity)
            {
                buffers.Release();
                buffers.instances = new GraphicsBuffer(GraphicsBuffer.Target.Append, capacity, Marshal.SizeOf<GrassInstance>());
                buffers.arguments = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawIndexedArgs.size);
                buffers.properties.SetBuffer(InstancesId, buffers.instances);
                buffers.capacity = capacity;
                buffers.uploadedIndexCount = 0;
            }

            uint indexCount = mesh.GetIndexCount(0);
            if (indexCount != buffers.uploadedIndexCount)
            {
                var arguments = new GraphicsBuffer.IndirectDrawIndexedArgs[1];
                arguments[0].indexCountPerInstance = indexCount;
                arguments[0].startIndex = mesh.GetIndexStart(0);
                arguments[0].baseVertexIndex = mesh.GetBaseVertex(0);
                // instanceCount goes in as 0 and CopyCount overwrites it after this frame's dispatch
                buffers.arguments.SetData(arguments);
                buffers.uploadedIndexCount = indexCount;
            }
            return buffers;
        }
    }
}
