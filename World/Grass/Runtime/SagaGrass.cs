using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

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
            public float widthScale;
            public float heightScale;
            public Vector2 terrainGradient;
        }

        static readonly int InstancesId = Shader.PropertyToID("_GrassInstances");
        static readonly int ClumpHeightId = Shader.PropertyToID("_GrassClumpHeight");
        static readonly int CameraPositionId = Shader.PropertyToID("_GrassCameraPosition");
        static readonly int PreviousCameraPositionId = Shader.PropertyToID("_GrassCameraPositionPrevious");
        static readonly int AppendId = Shader.PropertyToID("_GrassInstancesAppend");
        static readonly int ShadowAppendId = Shader.PropertyToID("_GrassShadowInstancesAppend");
        static readonly int ShadowRadiusId = Shader.PropertyToID("_GrassShadowRadius");
        static readonly int ShadowFadeStartId = Shader.PropertyToID("_GrassShadowFadeStart");
        static readonly int FarWidthScaleId = Shader.PropertyToID("_GrassFarWidthScale");
        static readonly int FarHeightScaleId = Shader.PropertyToID("_GrassFarHeightScale");
        static readonly int ThinAmountId = Shader.PropertyToID("_GrassThinAmount");
        static readonly int ThinDistanceId = Shader.PropertyToID("_GrassThinDistance");
        static readonly int HeightmapId = Shader.PropertyToID("_GrassHeightmap");
        static readonly int HeightmapTexelSizeId = Shader.PropertyToID("_GrassHeightmapTexelSize");
        static readonly int TerrainBoundsId = Shader.PropertyToID("_GrassTerrainBounds");
        static readonly int WindowOriginId = Shader.PropertyToID("_GrassWindowOrigin");
        static readonly int WindowCellsId = Shader.PropertyToID("_GrassWindowCells");
        static readonly int CellSizeId = Shader.PropertyToID("_GrassCellSize");
        static readonly int DensityId = Shader.PropertyToID("_GrassDensity");
        static readonly int SeedId = Shader.PropertyToID("_GrassSeed");
        static readonly int FrustumPlanesId = Shader.PropertyToID("_GrassFrustumPlanes");
        static readonly int ShadowReachId = Shader.PropertyToID("_GrassShadowReach");
        static readonly int ClumpRadiusId = Shader.PropertyToID("_GrassClumpRadius");
        static readonly int CameraXZId = Shader.PropertyToID("_GrassCameraXZ");
        static readonly int RadiusId = Shader.PropertyToID("_GrassRadius");
        static readonly int SlopeCosFullId = Shader.PropertyToID("_GrassSlopeCosFull");
        static readonly int SlopeCosBareId = Shader.PropertyToID("_GrassSlopeCosBare");
        static readonly int WaterHeightId = Shader.PropertyToID("_GrassWaterHeight");
        static readonly int OceanShoreId = Shader.PropertyToID("_GrassOceanShore");
        static readonly int PondShoreId = Shader.PropertyToID("_GrassPondShore");
        static readonly int PondBoundsId = Shader.PropertyToID("_GrassPondBounds");
        static readonly int PondHeightsId = Shader.PropertyToID("_GrassPondHeights");
        static readonly int PondCountId = Shader.PropertyToID("_GrassPondCount");
        static readonly int GroundTintId = Shader.PropertyToID("_GrassGroundTint");
        static readonly int GroundSlopeCosId = Shader.PropertyToID("_GrassGroundSlopeCos");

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

        [Tooltip("Metres from the camera where grass ends. Buffer memory and placement cost grow with its square.")]
        [FormerlySerializedAs("windowHalfWidth")]
        [Range(1f, 500f)] [SerializeField] float renderDistance = 20f;

        [Tooltip("Metres per cell; at most one clump per cell.")]
        [Min(0.1f)] [SerializeField] float cellSize = 0.5f;

        [Tooltip("Share of cells that grow a clump on flat, dry ground.")]
        [Range(0f, 1f)] [SerializeField] float density = 1f;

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

        [Tooltip("Clump width past Thin Distance, as a share of normal, the same everywhere. 1 keeps every clump the same width.")]
        [FormerlySerializedAs("farScale")]
        [Range(0.1f, 10f)] [SerializeField] float farWidthScale = 1f;

        [Tooltip("Clump height past Thin Distance, as a share of normal, the same everywhere. 1 keeps every clump the same height.")]
        [FormerlySerializedAs("farScale")]
        [Range(0.1f, 10f)] [SerializeField] float farHeightScale = 1f;

        [Tooltip("Share of clumps removed past Thin Distance, the same everywhere. 0 keeps every clump, 0.5 removes half, 1 removes all.")]
        [Range(0f, 1f)] [SerializeField] float thinAmount = 0f;

        [Tooltip("Metres from the camera where Thin Amount, Far Width Scale and Far Height Scale take over. 0 applies them everywhere; at or past Render Distance, none of them apply.")]
        [Range(0f, 500f)] [SerializeField] float thinDistance = 20f;

        [Tooltip("Feeds the cell hash. Change it for a different arrangement.")]
        [SerializeField] int seed = 1;

        [SerializeField] ShadowCastingMode castShadows = ShadowCastingMode.On;

        [Tooltip("Metres from the camera within which grass casts shadows; 0 casts none. Past a few metres a blade is finer than a shadow-map texel, so its shadow only flickers as it moves. Casters shrink into the ground over the last quarter.")]
        [Range(0f, 100f)] [SerializeField] float shadowDistance = 12f;

        [Tooltip("Colour the terrain moves toward wherever this grass grows, at every distance. Dark, so the gaps between blades read as shade at their roots; past the grass window it's all that shows of the field, so match it to the grass seen from afar. Alpha is how far the ground moves, 0 leaves the terrain alone.")]
        [SerializeField] Color groundTint = new Color(0.22f, 0.2f, 0.1f, 0.6f);

        [Tooltip("Debug: the Scene view places grass from this camera's position and frustum, so you can orbit outside it and watch its culling. Leave empty for normal placement.")]
        [SerializeField] Camera debugCullingCamera;

        // one append list and the indirect draw that reads it
        sealed class IndirectDraw
        {
            public GraphicsBuffer instances;
            public GraphicsBuffer arguments;
            public readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            public int capacity;
            // the clump mesh is rebuilt in place, so the mesh reference alone can't say the index count changed
            public uint uploadedIndexCount;

            public void Ensure(int requiredCapacity, Mesh mesh)
            {
                // one clump per cell at most, so a buffer the size of the cells it covers can't overflow
                if (capacity != requiredCapacity)
                {
                    Release();
                    instances = new GraphicsBuffer(GraphicsBuffer.Target.Append, requiredCapacity, Marshal.SizeOf<GrassInstance>());
                    arguments = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawIndexedArgs.size);
                    properties.SetBuffer(InstancesId, instances);
                    capacity = requiredCapacity;
                    uploadedIndexCount = 0;
                }

                uint indexCount = mesh.GetIndexCount(0);
                if (indexCount != uploadedIndexCount)
                {
                    var drawArguments = new GraphicsBuffer.IndirectDrawIndexedArgs[1];
                    drawArguments[0].indexCountPerInstance = indexCount;
                    drawArguments[0].startIndex = mesh.GetIndexStart(0);
                    drawArguments[0].baseVertexIndex = mesh.GetBaseVertex(0);
                    // instanceCount goes in as 0 and CopyCount overwrites it after this frame's dispatch
                    arguments.SetData(drawArguments);
                    uploadedIndexCount = indexCount;
                }
            }

            public void Release()
            {
                instances?.Release();
                arguments?.Release();
                instances = null;
                arguments = null;
                capacity = 0;
            }
        }

        sealed class CameraBuffers
        {
            // every clump in view, drawn without shadows
            public readonly IndirectDraw visible = new IndirectDraw();
            // the clumps near enough to cast, drawn ShadowsOnly
            public readonly IndirectDraw shadow = new IndirectDraw();
            // this camera's position at its last draw, for the motion vectors of the grass it parts; per camera because each camera leans the grass away from itself
            public Vector3 previousCameraPosition;
            public bool hasPreviousCameraPosition;

            public void Release()
            {
                visible.Release();
                shadow.Release();
            }
        }

        // the Scene and Game views each need their own window, count and draw
        readonly Dictionary<Camera, CameraBuffers> cameraBuffers = new Dictionary<Camera, CameraBuffers>();

        // built from the profile, never saved
        Mesh clumpMesh;
        GrassClumpProfile builtProfile;
        int builtVersion;
        // farthest vertex from the root at rest; the placement cull pads it for the camera lean
        float clumpRadius;

        // set by the dev overlay while it's shown, so a session without it never reads buffers back
        public static bool ReadBackCounts { get; set; }

        // the Game camera's counts, a few frames old
        public uint VisibleInstanceCount { get; private set; }
        public uint ShadowInstanceCount { get; private set; }
        public uint TrianglesPerClump => clumpMesh != null ? clumpMesh.GetIndexCount(0) / 3 : 0;

        // drawn per camera as it starts rendering: edit-mode Update doesn't run on every Scene view repaint, so a draw queued there would blink in and out
        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            // globals outlive the component, so without this the terrain stays tinted for grass that's no longer drawn
            Shader.SetGlobalColor(GroundTintId, Color.clear);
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

            int cells = Mathf.CeilToInt(renderDistance * 2f / cellSize);
            bool castsShadows = castShadows != ShadowCastingMode.Off && shadowDistance > 0f;
            float shadowRadius = castsShadows ? Mathf.Min(shadowDistance, renderDistance) : 0f;
            // the cells a circle of that radius can touch, plus one for the window's snap to whole cells; at least one, since the kernel binds the buffer even when nothing casts
            int shadowCells = Mathf.Clamp(Mathf.CeilToInt(shadowRadius * 2f / cellSize) + 1, 1, cells);
            CameraBuffers buffers = GetBuffers(camera, cells * cells, shadowCells * shadowCells, mesh);

            // the Scene view borrows the debug camera's viewpoint for placement, so what that camera culls shows up as missing grass from outside
            Camera cullingCamera = camera.cameraType == CameraType.SceneView && debugCullingCamera != null ? debugCullingCamera : camera;
            Vector3 cameraPosition = cullingCamera.transform.position;
            // floor, not a cast: truncation sends -0.3 and +0.3 to the same cell, making cell 0 twice as wide
            int originX = Mathf.FloorToInt(cameraPosition.x / cellSize) - cells / 2;
            int originZ = Mathf.FloorToInt(cameraPosition.z / cellSize) - cells / 2;

            int kernel = placement.FindKernel("Place");
            buffers.visible.instances.SetCounterValue(0);
            buffers.shadow.instances.SetCounterValue(0);
            placement.SetBuffer(kernel, AppendId, buffers.visible.instances);
            placement.SetBuffer(kernel, ShadowAppendId, buffers.shadow.instances);
            placement.SetTexture(kernel, HeightmapId, heightmap);
            placement.SetVector(HeightmapTexelSizeId, new Vector4(1f / heightmap.width, 1f / heightmap.height, heightmap.width, heightmap.height));
            placement.SetVector(TerrainBoundsId, terrainBounds);
            placement.SetInts(WindowOriginId, originX, originZ);
            placement.SetInt(WindowCellsId, cells);
            placement.SetFloat(CellSizeId, cellSize);
            placement.SetFloat(DensityId, density);
            placement.SetInt(SeedId, seed);

            // smoothstep divides by the gap between its edges, so equal angles would give NaN density
            float bareAngle = Mathf.Max(slopeBare, slopeFull + 0.1f);
            placement.SetFloat(SlopeCosFullId, Mathf.Cos(slopeFull * Mathf.Deg2Rad));
            placement.SetFloat(SlopeCosBareId, Mathf.Cos(bareAngle * Mathf.Deg2Rad));

            // the terrain shader works out the same grass share per pixel, so it gets the slope limits the compute does; global, because the terrain's material isn't this component's to write
            Shader.SetGlobalColor(GroundTintId, groundTint);
            Shader.SetGlobalVector(GroundSlopeCosId, new Vector2(Mathf.Cos(slopeFull * Mathf.Deg2Rad), Mathf.Cos(bareAngle * Mathf.Deg2Rad)));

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
            placement.SetFloat(RadiusId, renderDistance);
            placement.SetFloat(ShadowRadiusId, shadowRadius);
            placement.SetFloat(ShadowFadeStartId, shadowRadius * 0.75f);
            placement.SetFloat(FarWidthScaleId, farWidthScale);
            placement.SetFloat(FarHeightScaleId, farHeightScale);
            placement.SetFloat(ThinAmountId, thinAmount);
            placement.SetFloat(ThinDistanceId, thinDistance);

            GeometryUtility.CalculateFrustumPlanes(cullingCamera, FrustumPlanes);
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
            if (sun != null && castsShadows)
            {
                Vector3 rayDirection = sun.transform.forward;
                // a tip at height h travels h / sin(elevation) along the ray to the ground; floored so a setting sun can't stretch it without bound
                float sinElevation = Mathf.Max(-rayDirection.y, 0.1f);
                shadowReach = rayDirection * (mesh.bounds.max.y * Mathf.Max(farHeightScale, 1f) / sinElevation);
            }
            placement.SetVector(ShadowReachId, shadowReach);

            // 8x8 threads per group, rounded up; the kernel discards the overhang
            int groups = (cells + 7) / 8;
            placement.Dispatch(kernel, groups, groups, 1);
            // instanceCount is the args' second uint, so the counter lands 4 bytes in
            GraphicsBuffer.CopyCount(buffers.visible.instances, buffers.visible.arguments, sizeof(uint));
            GraphicsBuffer.CopyCount(buffers.shadow.instances, buffers.shadow.arguments, sizeof(uint));

            // Game camera only: the Scene view places its own window, and mixing the two would make the count jump
            if (ReadBackCounts && camera.cameraType == CameraType.Game)
            {
                AsyncGPUReadback.Request(buffers.visible.arguments, request =>
                {
                    // the component can be destroyed before the copy lands
                    if (this != null && !request.hasError) VisibleInstanceCount = request.GetData<uint>()[1];
                });
                AsyncGPUReadback.Request(buffers.shadow.arguments, request =>
                {
                    if (this != null && !request.hasError) ShadowInstanceCount = request.GetData<uint>()[1];
                });
            }

            Bounds clumpBounds = mesh.bounds;
            // the first draw has no past, so it reports no lean motion instead of a jump from the origin
            if (!buffers.hasPreviousCameraPosition) buffers.previousCameraPosition = cameraPosition;
            SetDrawProperties(buffers.visible.properties, clumpBounds, cameraPosition, buffers.previousCameraPosition, heightmap, terrainBounds);
            SetDrawProperties(buffers.shadow.properties, clumpBounds, cameraPosition, buffers.previousCameraPosition, heightmap, terrainBounds);
            buffers.previousCameraPosition = cameraPosition;
            buffers.hasPreviousCameraPosition = true;

            // a Far Width above 1 makes the outer clumps the widest
            float clumpReach = Mathf.Max(clumpBounds.extents.x, clumpBounds.extents.z) * Mathf.Max(farWidthScale, 1f);

            // ShadowsOnly asks for the grass's shadow without the grass, so the visible list isn't drawn
            if (castShadows != ShadowCastingMode.ShadowsOnly)
            {
                var visibleParams = new RenderParams(material)
                {
                    camera = camera,
                    worldBounds = DrawBounds(cameraPosition, renderDistance + clumpReach),
                    matProps = buffers.visible.properties,
                    // the shadow list casts for it, so this draw stays out of every cascade
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = gameObject.layer,
                    // per object, so URP runs the shader's MotionVectors pass on this draw; the default covers camera motion only
                    motionVectorMode = MotionVectorGenerationMode.Object,
                };
                Graphics.RenderMeshIndirect(visibleParams, mesh, buffers.visible.arguments);
            }

            if (castsShadows)
            {
                var shadowParams = new RenderParams(material)
                {
                    camera = camera,
                    // as tight as the casters, so URP skips the cascades this box doesn't reach
                    worldBounds = DrawBounds(cameraPosition, shadowRadius + clumpReach),
                    matProps = buffers.shadow.properties,
                    shadowCastingMode = ShadowCastingMode.ShadowsOnly,
                    layer = gameObject.layer,
                };
                Graphics.RenderMeshIndirect(shadowParams, mesh, buffers.shadow.arguments);
            }
        }

        // the camera stands inside this box, so the view never culls it; the height only has to keep shadow-caster culling from rejecting hills in the window
        static Bounds DrawBounds(Vector3 cameraPosition, float horizontalReach)
        {
            float width = (horizontalReach + 1f) * 2f;
            return new Bounds(cameraPosition, new Vector3(width, 1000f, width));
        }

        static void SetDrawProperties(MaterialPropertyBlock properties, Bounds clumpBounds, Vector3 cameraPosition, Vector3 previousCameraPosition, Texture heightmap, Vector4 terrainBounds)
        {
            // object-space height of the tallest tip, so the shader's 0-1 lean height matches this mesh
            properties.SetFloat(ClumpHeightId, Mathf.Max(clumpBounds.max.y, 1e-4f));
            // this camera's own position for the near-camera lean; the shadow pass renders from the sun, so it can't rely on the built-in camera position
            properties.SetVector(CameraPositionId, cameraPosition);
            properties.SetVector(PreviousCameraPositionId, previousCameraPosition);
            // the placement compute's terrain inputs, so each card sinks or lifts to the ground under its own vertices
            properties.SetTexture(HeightmapId, heightmap);
            properties.SetVector(HeightmapTexelSizeId, new Vector4(1f / heightmap.width, 1f / heightmap.height, heightmap.width, heightmap.height));
            properties.SetVector(TerrainBoundsId, terrainBounds);
        }

        CameraBuffers GetBuffers(Camera camera, int visibleCapacity, int shadowCapacity, Mesh mesh)
        {
            if (!cameraBuffers.TryGetValue(camera, out CameraBuffers buffers))
            {
                buffers = new CameraBuffers();
                cameraBuffers.Add(camera, buffers);
            }
            buffers.visible.Ensure(visibleCapacity, mesh);
            buffers.shadow.Ensure(shadowCapacity, mesh);
            return buffers;
        }
    }
}
