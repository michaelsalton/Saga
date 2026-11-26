using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Saga.Rendering.Editor
{
    // generates the furnace scene and everything it depends on, so the test setup lives in code instead of in hand-edited assets
    public static class SagaFurnaceBuilder
    {
        // in the project, not the package: an installed package is read-only, and generated content belongs to whoever generates it
        public const string RootFolder = "Assets/Saga/Furnace";
        public const string ScenePath = RootFolder + "/Furnace.unity";
        const string MaterialFolder = RootFolder + "/Materials";
        const string SkyMaterialPath = RootFolder + "/FurnaceSky.mat";
        const string ReflectionCubemapPath = RootFolder + "/FurnaceReflection.asset";
        // outside RootFolder, because a rebuild deletes RootFolder and would take the HDRI with it
        const string HdriFolder = "Assets/Saga/FurnaceHdri";
        // inside RootFolder: regenerated on every rebuild, so losing it to the folder delete costs nothing
        const string StudioHdriPath = RootFolder + "/FurnaceStudio.exr";
        const string StudioSkyMaterialPath = RootFolder + "/FurnaceStudioSky.mat";
        // 2:1 for the equirect layout; 1024 wide gives the 10-degree panel about 28 pixels across
        const int EquirectWidth = 1024;
        const int EquirectHeight = 512;
        // outside RootFolder for the same reason as the HDRI: a rebuild deletes RootFolder
        const string RendererPath = "Assets/Saga/FurnaceSettings/SagaFurnaceRenderer.asset";
        const string PipelinePath = "Assets/Saga/FurnaceSettings/SagaFurnaceRPAsset.asset";
        // GUIDs of SagaRenderer.asset and SagaRPAsset.asset, the assets the furnace copies start from
        const string SourceRendererGuid = "6738b89873dbb5442a9171bc78b2afc2";
        const string SourcePipelineGuid = "931e7a5dc5ed1004c92deb18f08281e8";

        const int RoughnessSteps = 11;
        const float SphereSpacing = 1.25f;
        // far enough that an 11-sphere row fits a 16:9 frame at 30 degrees; the narrow FOV keeps edge spheres from stretching
        const float CameraDistance = 16f;
        const float CameraFieldOfView = 30f;
        // at 6 radii this frames about two radii across, centred on the silhouette: half sphere, half background
        const float CloseUpFieldOfView = 20f;
        // a smooth dielectric: the Fresnel rise at grazing angles is strongest relative to its 4% face-on reflectance
        const string CloseUpSphereName = "Dielectric R0.2";
        // rough metal loses the most energy to single-scatter GGX, so it's the sphere that shows multi-scattering compensation best
        const string CentredSphereName = "Metal R1.0";

        // under the grid, so it's in frame when the scene opens; the furnace hides it outside the Horizon view and the spheres inside it
        static readonly Vector3 HorizonOrigin = new Vector3(0f, -2f, 0f);
        // the built-in Plane is 10 units across; 100 pushes its far edge close enough to the horizon to read as one
        const float HorizonPlaneScale = 10f;
        // one texture tile per unit, so each dome is 1/8 of a unit: many pixels near the camera, sub-pixel far off
        const float HorizonTilesPerUnit = 1f;
        const float HorizonCameraHeight = 0.3f;
        // pitched down so the near floor fills most of the frame, with the horizon and a band of sky above it
        const float HorizonCameraPitch = 7f;
        const string HorizonNormalMapPath = RootFolder + "/FurnaceDomes.png";
        const string HorizonMaterialPath = MaterialFolder + "/Furnace Horizon Plane.mat";
        const string HorizonHeightMapPath = RootFolder + "/FurnaceDomesHeight.exr";
        const int DomeTextureSize = 512;
        const int DomesPerTile = 8;
        // radius as a fraction of the dome's cell, leaving a flat gap between neighbours
        const float DomeRadiusInCell = 0.45f;
        // dome height as a fraction of its radius; 0.5 gives a steepest slope of about 38 degrees, so reflections can dip 75 degrees
        const float DomeHeightToRadius = 0.5f;

        static readonly (string label, float metallic)[] SphereRows = { ("Dielectric", 0f), ("Metal", 1f) };

        public static bool SceneExists => AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null;

        // loads without creating, for callers that run on every domain reload and mustn't generate assets as a side effect
        public static UniversalRenderPipelineAsset LoadPipeline() => AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);

        // a copy of SagaRPAsset, so shadows, HDR and precision match the game; only its renderer list differs
        public static UniversalRenderPipelineAsset EnsurePipeline()
        {
            ScriptableRendererData furnaceRenderer = EnsureRenderer();
            if (furnaceRenderer == null) return null;

            UniversalRenderPipelineAsset pipeline = LoadPipeline();
            if (pipeline == null)
            {
                string sourcePath = AssetDatabase.GUIDToAssetPath(SourcePipelineGuid);
                // CopyAsset fails into a folder that doesn't exist yet, as in a project that never built the furnace
                EnsureFolder(Path.GetDirectoryName(PipelinePath).Replace('\\', '/'));
                if (string.IsNullOrEmpty(sourcePath) || !AssetDatabase.CopyAsset(sourcePath, PipelinePath))
                {
                    Debug.LogError($"[SagaFurnace] Couldn't copy SagaRPAsset to {PipelinePath}");
                    return null;
                }
                pipeline = LoadPipeline();
            }

            // the furnace renderer as the only entry makes it the default for every camera, the scene view included
            var serializedPipeline = new SerializedObject(pipeline);
            SerializedProperty rendererList = serializedPipeline.FindProperty("m_RendererDataList");
            SerializedProperty defaultIndex = serializedPipeline.FindProperty("m_DefaultRendererIndex");
            // R11G11B10 has 6 mantissa bits, so anything within about 0.4% of 1.0 lands on exactly 1.0 and the furnace can't see it; RGBA16F resolves about 0.05%
            SerializedProperty colorBufferPrecision = serializedPipeline.FindProperty("m_HDRColorBufferPrecision");
            bool alreadyFurnaceOnly = rendererList.arraySize == 1
                && rendererList.GetArrayElementAtIndex(0).objectReferenceValue == furnaceRenderer
                && defaultIndex.intValue == 0;
            bool alreadyPrecise = colorBufferPrecision.intValue == (int)HDRColorBufferPrecision._64Bits;

            if (!alreadyFurnaceOnly || !alreadyPrecise)
            {
                rendererList.arraySize = 1;
                rendererList.GetArrayElementAtIndex(0).objectReferenceValue = furnaceRenderer;
                defaultIndex.intValue = 0;
                colorBufferPrecision.intValue = (int)HDRColorBufferPrecision._64Bits;
                serializedPipeline.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }

            return pipeline;
        }

        // the renderer is reused rather than recreated, so its GUID, and the furnace pipeline's reference to it, survive a rebuild
        static ScriptableRendererData EnsureRenderer()
        {
            var furnaceRenderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
            if (furnaceRenderer == null)
            {
                string sourcePath = AssetDatabase.GUIDToAssetPath(SourceRendererGuid);
                EnsureFolder(Path.GetDirectoryName(RendererPath).Replace('\\', '/'));
                if (string.IsNullOrEmpty(sourcePath) || !AssetDatabase.CopyAsset(sourcePath, RendererPath))
                {
                    Debug.LogError($"[SagaFurnace] Couldn't copy SagaRenderer to {RendererPath}");
                    return null;
                }
                furnaceRenderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
            }

            // every feature off: each one adds, removes or reshapes light the BRDF didn't produce
            foreach (ScriptableRendererFeature feature in furnaceRenderer.rendererFeatures)
            {
                if (feature == null || !feature.isActive) continue;
                feature.SetActive(false);
                EditorUtility.SetDirty(feature);
            }
            EditorUtility.SetDirty(furnaceRenderer);
            AssetDatabase.SaveAssets();
            return furnaceRenderer;
        }

        public static void BuildScene()
        {
            if (EnsurePipeline() == null) return;

            Shader skyShader = Shader.Find("Saga/FurnaceSky");
            Shader standardShader = Shader.Find("Saga/Standard");
            if (skyShader == null || standardShader == null)
            {
                Debug.LogError("[SagaFurnace] Saga/FurnaceSky or Saga/Standard shader not found");
                return;
            }

            // opened before the old folder is deleted, so the furnace scene is never deleted while it's the open scene
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(RootFolder)) AssetDatabase.DeleteAsset(RootFolder);
            EnsureFolder(RootFolder);
            EnsureFolder(MaterialFolder);

            var skyMaterial = new Material(skyShader) { name = "FurnaceSky" };
            AssetDatabase.CreateAsset(skyMaterial, SkyMaterialPath);
            Cubemap reflectionCubemap = CreateReflectionCubemap();
            Cubemap studioHdri = CreateStudioHdri();
            Material studioSkyMaterial = CreateStudioSkyMaterial(studioHdri);

            Camera gridCamera = CreateCamera("Furnace Camera", CameraFieldOfView, true);
            gridCamera.transform.position = new Vector3(0f, 0f, -CameraDistance);
            gridCamera.tag = "MainCamera";
            // the furnace places it; it starts off so the grid is what a fresh scene shows
            Camera closeUpCamera = CreateCamera("Furnace Close-up Camera", CloseUpFieldOfView, false);

            Camera horizonCamera = CreateCamera("Furnace Horizon Camera", CameraFieldOfView, false);
            horizonCamera.transform.SetPositionAndRotation(HorizonOrigin + new Vector3(0f, HorizonCameraHeight, 0f), Quaternion.Euler(HorizonCameraPitch, 0f, 0f));
            // narrow like the close-up, so perspective doesn't stretch the sphere's rim; the furnace places it
            Camera sphereCamera = CreateCamera("Furnace Sphere Camera", CloseUpFieldOfView, false);

            Transform sphereGrid = CreateSphereGrid(standardShader);
            Renderer horizonPlane = CreateHorizonPlane(standardShader);
            // the furnace is wired last, since it needs the cameras and spheres to exist before its first apply
            CreateFurnace(skyMaterial, reflectionCubemap, studioSkyMaterial, studioHdri, gridCamera, closeUpCamera, horizonCamera, sphereCamera, sphereGrid, horizonPlane);

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        // half float stores 1.0 exactly with no sRGB curve; one mip is enough because every roughness level would blur white to white
        static Cubemap CreateReflectionCubemap()
        {
            const int faceSize = 8;
            var reflectionCubemap = new Cubemap(faceSize, TextureFormat.RGBAHalf, false) { name = "FurnaceReflection" };
            var whitePixels = new Color[faceSize * faceSize];
            for (int i = 0; i < whitePixels.Length; i++) whitePixels[i] = Color.white;
            for (int face = 0; face < 6; face++) reflectionCubemap.SetPixels(whitePixels, (CubemapFace)face);
            reflectionCubemap.Apply();
            AssetDatabase.CreateAsset(reflectionCubemap, ReflectionCubemapPath);
            return reflectionCubemap;
        }

        // renderer index stays at its default of -1, so it follows whichever pipeline is active instead of naming a slot
        static Camera CreateCamera(string cameraName, float fieldOfView, bool startEnabled)
        {
            var cameraObject = new GameObject(cameraName);

            var furnaceCamera = cameraObject.AddComponent<Camera>();
            furnaceCamera.enabled = startEnabled;
            furnaceCamera.clearFlags = CameraClearFlags.Skybox;
            furnaceCamera.fieldOfView = fieldOfView;
            furnaceCamera.nearClipPlane = 0.1f;
            furnaceCamera.farClipPlane = 100f;
            furnaceCamera.allowHDR = true;

            var cameraData = furnaceCamera.GetUniversalAdditionalCameraData();
            // no tonemapping or grading: radiance 1 has to reach the screen as display white, or the background stops being the reference
            cameraData.renderPostProcessing = false;
            cameraData.antialiasing = AntialiasingMode.None;
            cameraData.renderShadows = false;
            return furnaceCamera;
        }

        // equirect EXR rather than a Cubemap asset: only an imported texture gets the importer's GGX convolution, an in-memory cubemap's mips are box filtered
        static Cubemap CreateStudioHdri()
        {
            // float and linear: the panel's radiance of 20 has to survive, and lighting reads the values as physical radiance
            var equirect = new Texture2D(EquirectWidth, EquirectHeight, TextureFormat.RGBAFloat, false, true);
            var pixels = new Color[EquirectWidth * EquirectHeight];

            for (int y = 0; y < EquirectHeight; y++)
            {
                // pixel centres, so the poles and the seam aren't sampled twice
                float latitude = ((y + 0.5f) / EquirectHeight - 0.5f) * Mathf.PI;
                for (int x = 0; x < EquirectWidth; x++)
                {
                    float longitude = ((x + 0.5f) / EquirectWidth - 0.5f) * 2f * Mathf.PI;
                    var direction = new Vector3(Mathf.Cos(latitude) * Mathf.Sin(longitude), Mathf.Sin(latitude), Mathf.Cos(latitude) * Mathf.Cos(longitude));
                    pixels[y * EquirectWidth + x] = StudioRadiance(direction);
                }
            }

            equirect.SetPixels(pixels);
            byte[] exrBytes = equirect.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat);
            Object.DestroyImmediate(equirect);
            // GetFullPath resolves the Packages/ virtual path to the package's folder on disk
            File.WriteAllBytes(Path.GetFullPath(StudioHdriPath), exrBytes);
            AssetDatabase.ImportAsset(StudioHdriPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = (TextureImporter)AssetImporter.GetAtPath(StudioHdriPath);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureShape = TextureImporterShape.TextureCube;
            settings.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            // each mip blurred by a GGX lobe matching the roughness URP maps to it: the prefiltered environment map
            settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            settings.seamlessCubemap = true;
            settings.mipmapEnabled = true;
            importer.SetTextureSettings(settings);
            // compression would quantize the panel edge the test is reading
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Cubemap>(StudioHdriPath);
        }

        // sky gradient over the whole sphere plus one soft panel light; each feature exposes a specific BRDF term
        static Color StudioRadiance(Vector3 direction)
        {
            // abs: the lower hemisphere mirrors the upper, brightest at the horizon and deepest at both poles
            Color sky = Color.Lerp(new Color(0.6f, 0.7f, 0.9f), new Color(0.2f, 0.3f, 0.6f), Mathf.Abs(direction.y));

            // sharp in the low-roughness mips, it should blur steadily across the sphere row
            Vector3 panelDirection = new Vector3(0.5f, 0.6f, -0.6f).normalized;
            float panelCosine = Vector3.Dot(direction, panelDirection);
            // about 10 degrees wide, so the importer's sampling resolves it instead of turning it into fireflies
            if (panelCosine > Mathf.Cos(10f * Mathf.Deg2Rad)) return sky + new Color(20f, 20f, 20f);

            return sky;
        }

        // the background samples mip 0, which the convolution leaves sharp, so it shows what the spheres are reflecting
        static Material CreateStudioSkyMaterial(Cubemap studioHdri)
        {
            Shader cubemapSkyShader = Shader.Find("Skybox/Cubemap");
            if (cubemapSkyShader == null || studioHdri == null)
            {
                Debug.LogError("[SagaFurnace] Skybox/Cubemap shader or the generated studio HDRI is missing; HDRI mode won't have an environment");
                return null;
            }

            var studioSkyMaterial = new Material(cubemapSkyShader) { name = "FurnaceStudioSky" };
            studioSkyMaterial.SetTexture("_Tex", studioHdri);
            AssetDatabase.CreateAsset(studioSkyMaterial, StudioSkyMaterialPath);
            return studioSkyMaterial;
        }

        // a hand-supplied HDRI in HdriFolder wins over the generated studio, so a real capture can be compared without editing code
        static void CreateFurnace(Material skyMaterial, Cubemap reflectionCubemap, Material studioSkyMaterial, Cubemap studioHdri, Camera gridCamera, Camera closeUpCamera, Camera horizonCamera, Camera sphereCamera, Transform sphereGrid, Renderer horizonPlane)
        {
            var furnaceObject = new GameObject("Furnace");
            var furnace = furnaceObject.AddComponent<SagaFurnace>();

            Material hdriSkyMaterial = FindInHdriFolder<Material>();
            Cubemap hdriReflection = FindInHdriFolder<Cubemap>();
            // both or neither, so the background and the reflections always come from the same environment
            if (hdriSkyMaterial == null || hdriReflection == null)
            {
                hdriSkyMaterial = studioSkyMaterial;
                hdriReflection = studioHdri;
            }

            var serializedFurnace = new SerializedObject(furnace);
            serializedFurnace.FindProperty("skyMaterial").objectReferenceValue = skyMaterial;
            serializedFurnace.FindProperty("reflectionCubemap").objectReferenceValue = reflectionCubemap;
            serializedFurnace.FindProperty("hdriSkyMaterial").objectReferenceValue = hdriSkyMaterial;
            serializedFurnace.FindProperty("hdriReflection").objectReferenceValue = hdriReflection;
            serializedFurnace.FindProperty("gridCamera").objectReferenceValue = gridCamera;
            serializedFurnace.FindProperty("closeUpCamera").objectReferenceValue = closeUpCamera;
            serializedFurnace.FindProperty("horizonCamera").objectReferenceValue = horizonCamera;
            serializedFurnace.FindProperty("horizonPlane").objectReferenceValue = horizonPlane;
            serializedFurnace.FindProperty("sphereGrid").objectReferenceValue = sphereGrid;
            Transform closeUpSphere = sphereGrid.Find(CloseUpSphereName);
            serializedFurnace.FindProperty("closeUpSphere").objectReferenceValue = closeUpSphere != null ? closeUpSphere.GetComponent<Renderer>() : null;
            serializedFurnace.FindProperty("sphereCamera").objectReferenceValue = sphereCamera;
            Transform centredSphere = sphereGrid.Find(CentredSphereName);
            serializedFurnace.FindProperty("centredSphere").objectReferenceValue = centredSphere != null ? centredSphere.GetComponent<Renderer>() : null;
            serializedFurnace.ApplyModifiedPropertiesWithoutUndo();

            // OnEnable already ran from AddComponent with empty references; cycling it applies the environment now that they're set
            furnace.enabled = false;
            furnace.enabled = true;
        }

        // rows are metallic 0 and 1, columns step roughness 0 to 1: the two axes the environment BRDF fit and energy compensation depend on
        static Transform CreateSphereGrid(Shader standardShader)
        {
            var gridRoot = new GameObject("Spheres");
            float rowCentre = (SphereRows.Length - 1) * 0.5f;
            float columnCentre = (RoughnessSteps - 1) * 0.5f;

            for (int row = 0; row < SphereRows.Length; row++)
            {
                (string label, float metallic) = SphereRows[row];
                for (int column = 0; column < RoughnessSteps; column++)
                {
                    float roughness = column / (float)(RoughnessSteps - 1);
                    string roughnessLabel = roughness.ToString("0.0", CultureInfo.InvariantCulture);
                    string sphereName = $"{label} R{roughnessLabel}";

                    // albedo 1: anything less reflects less than the sky by design, and the sphere would show even with a perfect BRDF
                    var material = new Material(standardShader) { name = sphereName };
                    material.SetColor("_BaseColor", Color.white);
                    material.SetFloat("_Roughness", roughness);
                    material.SetFloat("_Metallic", metallic);
                    AssetDatabase.CreateAsset(material, $"{MaterialFolder}/Furnace {sphereName}.mat");

                    GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Object.DestroyImmediate(sphere.GetComponent<Collider>());
                    sphere.name = sphereName;
                    sphere.transform.SetParent(gridRoot.transform, false);
                    sphere.transform.localPosition = new Vector3((column - columnCentre) * SphereSpacing, (rowCentre - row) * SphereSpacing, 0f);

                    var sphereRenderer = sphere.GetComponent<MeshRenderer>();
                    sphereRenderer.sharedMaterial = material;
                    sphereRenderer.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            return gridRoot.transform;
        }

        // a smooth bumped mirror: metal so the leak is bright at every angle, smooth so leaked reflections read as sky rather than grey haze
        static Renderer CreateHorizonPlane(Shader standardShader)
        {
            Texture2D domeNormalMap = CreateDomeNormalMap();
            Texture2D domeHeightMap = CreateDomeHeightMap();

            var material = new Material(standardShader) { name = "Furnace Horizon Plane" };
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Roughness", 0.15f);
            material.SetTexture("_NormalMap", domeNormalMap);
            // the tilt is authored in the texture, so scale 1 keeps the 38 degree slope the dome height was chosen for
            material.SetFloat("_NormalScale", 1f);
            // the plane's 0-1 uv spans its whole width, so this sets tiles per unit
            float tiles = HorizonPlaneScale * 10f * HorizonTilesPerUnit;
            material.SetTextureScale("_BaseMap", new Vector2(tiles, tiles));

            // POM hides the back slopes a real height field would hide, which is most of what horizon occlusion darkens
            material.SetFloat("_POM", 1f);
            material.EnableKeyword("_POM_ON");
            material.SetTexture("_HeightMap", domeHeightMap);
            // in UV units, and one tile is one UV unit, so this is the dome height as a fraction of a tile
            material.SetFloat("_POMDepth", DomeHeightToRadius * DomeRadiusInCell / DomesPerTile);
            // at 7 degrees a ray shears across about 1.5 dome cells, so the grazing count sets how finely each dome is crossed
            material.SetFloat("_POMSteps", 64f);
            material.SetFloat("_POMMinSteps", 8f);
            // the ORM map stays the default white, so AO is 1 and the occlusion toggle isolates horizon occlusion alone
            AssetDatabase.CreateAsset(material, HorizonMaterialPath);

            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(plane.GetComponent<Collider>());
            plane.name = "Horizon Plane";
            plane.transform.position = HorizonOrigin;
            plane.transform.localScale = new Vector3(HorizonPlaneScale, 1f, HorizonPlaneScale);

            var planeRenderer = plane.GetComponent<MeshRenderer>();
            planeRenderer.sharedMaterial = material;
            planeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            return planeRenderer;
        }

        // a grid of smooth domes: every dome has a slope facing away from the camera, which is where reflections dip below the surface
        static Texture2D CreateDomeNormalMap()
        {
            var normalTexture = new Texture2D(DomeTextureSize, DomeTextureSize, TextureFormat.RGBA32, false, true);
            var pixels = new Color[DomeTextureSize * DomeTextureSize];
            float domeHeight = DomeHeightToRadius * DomeRadiusInCell;

            for (int y = 0; y < DomeTextureSize; y++)
            {
                for (int x = 0; x < DomeTextureSize; x++)
                {
                    float cellX = DomeCellOffset(x);
                    float cellY = DomeCellOffset(y);
                    float radiusSq = (cellX * cellX + cellY * cellY) / (DomeRadiusInCell * DomeRadiusInCell);

                    // height h = A(1 - r^2/R^2)^2: zero slope at the centre and at the rim, so domes meet the flat floor without a crease
                    float slopeScale = radiusSq < 1f ? 4f * domeHeight * (1f - radiusSq) / (DomeRadiusInCell * DomeRadiusInCell) : 0f;
                    // the normal of a height field is (-dh/dx, -dh/dy, 1), and dh/dx = -slopeScale * x
                    Vector3 normal = new Vector3(slopeScale * cellX, slopeScale * cellY, 1f).normalized;
                    pixels[y * DomeTextureSize + x] = new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f, 1f);
                }
            }

            normalTexture.SetPixels(pixels);
            byte[] pngBytes = normalTexture.EncodeToPNG();
            Object.DestroyImmediate(normalTexture);
            File.WriteAllBytes(Path.GetFullPath(HorizonNormalMapPath), pngBytes);
            AssetDatabase.ImportAsset(HorizonNormalMapPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = (TextureImporter)AssetImporter.GetAtPath(HorizonNormalMapPath);
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            // at grazing angles a pixel covers a long thin strip of texture; trilinear sizes the mip to the long side and blurs the domes flat
            importer.anisoLevel = 16;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(HorizonNormalMapPath);
        }

        // the same h = A(1 - r^2/R^2)^2 the normal map differentiates, so the march and the shading agree on where each dome is
        static Texture2D CreateDomeHeightMap()
        {
            // half float: 8 bits would terrace the gentle dome tops into steps the march snaps between
            var heightTexture = new Texture2D(DomeTextureSize, DomeTextureSize, TextureFormat.RGBAHalf, false, true);
            var pixels = new Color[DomeTextureSize * DomeTextureSize];

            for (int y = 0; y < DomeTextureSize; y++)
            {
                for (int x = 0; x < DomeTextureSize; x++)
                {
                    float cellX = DomeCellOffset(x);
                    float cellY = DomeCellOffset(y);
                    float radiusSq = (cellX * cellX + cellY * cellY) / (DomeRadiusInCell * DomeRadiusInCell);
                    // Saga's march starts at 1 and descends, so 1 is the dome peak at the mesh plane and 0 the floor _POMDepth below it
                    float falloff = radiusSq < 1f ? 1f - radiusSq : 0f;
                    float height = falloff * falloff;
                    pixels[y * DomeTextureSize + x] = new Color(height, height, height, 1f);
                }
            }

            heightTexture.SetPixels(pixels);
            byte[] exrBytes = heightTexture.EncodeToEXR(Texture2D.EXRFlags.CompressZIP);
            Object.DestroyImmediate(heightTexture);
            File.WriteAllBytes(Path.GetFullPath(HorizonHeightMapPath), exrBytes);
            AssetDatabase.ImportAsset(HorizonHeightMapPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = (TextureImporter)AssetImporter.GetAtPath(HorizonHeightMapPath);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            // grazing march samples stretch along the view direction, same reason the normal map is anisotropic
            importer.anisoLevel = 16;
            // block compression would quantize the heights the march compares against
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(HorizonHeightMapPath);
        }

        // position inside this pixel's dome cell, -0.5 to 0.5 from the cell centre; pixel centres so the tile edge repeats seamlessly
        static float DomeCellOffset(int pixel)
        {
            return ((pixel + 0.5f) / DomeTextureSize * DomesPerTile) % 1f - 0.5f;
        }

        // the first asset of that type, or null; the component recreated on every rebuild would otherwise lose a hand-assigned HDRI
        static T FindInHdriFolder<T>() where T : Object
        {
            if (!AssetDatabase.IsValidFolder(HdriFolder)) return null;
            string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { HdriFolder });
            if (guids.Length == 0) return null;
            return AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folderPath));
        }
    }
}
