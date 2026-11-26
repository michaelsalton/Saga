using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Rendering
{
    public enum SagaFurnaceEnvironment
    {
        Furnace,
        Hdri,
    }

    public enum SagaFurnaceView
    {
        Grid,
        CloseUp,
        Horizon,
        // appended so scenes saved with the first three keep their serialized index
        Sphere,
    }

    // holds a scene at the white furnace: one radiance from every direction and no other light, so a white energy-conserving material vanishes
    [ExecuteAlways]
    [AddComponentMenu("Saga/Rendering/Furnace")]
    [DisallowMultipleComponent]
    public class SagaFurnace : MonoBehaviour
    {
        [Tooltip("Furnace for the energy test, HDRI to see the same spheres under real lighting.")]
        [SerializeField] SagaFurnaceEnvironment environment = SagaFurnaceEnvironment.Furnace;

        [Header("Furnace")]
        [Tooltip("Radiance arriving from every direction. A white albedo-1 sphere should still vanish, since it reflects exactly what surrounds it. LDR: post-processing is off, so anything above 1 would clip.")]
        [ColorUsage(false, false)]
        [SerializeField] Color skyColor = Color.white;

        [Tooltip("Uniform skybox: what the background and any skybox capture see.")]
        [SerializeField] Material skyMaterial;

        [Tooltip("Default reflection cubemap. Refilled with the sky colour on load, so its stored pixels don't matter.")]
        [SerializeField] Cubemap reflectionCubemap;

        [Header("HDRI")]
        [Tooltip("Skybox/Cubemap material sampling the cubemap below, so the background matches the reflections.")]
        [SerializeField] Material hdriSkyMaterial;

        [Tooltip("Import with Convolution Type: Specular (Glossy Reflection) and an HDR format, so each mip is GGX-prefiltered for the roughness URP maps to it.")]
        [SerializeField] Cubemap hdriReflection;

        [Header("View")]
        [Tooltip("Grid shows every roughness side by side; Close-up fills the frame with one sphere's silhouette, where N dot V falls to 0; Horizon looks along a bumped mirror plane, where reflections dip below the surface; Sphere centres one sphere alone in the frame.")]
        [SerializeField] SagaFurnaceView view = SagaFurnaceView.Grid;

        [SerializeField] Camera gridCamera;

        [Tooltip("Placed by the component from the close-up sphere, so it re-aims whenever the sphere changes.")]
        [SerializeField] Camera closeUpCamera;

        [Tooltip("Root of the spheres; every one except the close-up sphere is hidden in Close-up so neighbours don't cover the background around the rim.")]
        [SerializeField] Transform sphereGrid;

        [SerializeField] Renderer closeUpSphere;

        [Tooltip("Camera distance from the sphere centre, in sphere radii. Closer bends the view rays more across the frame.")]
        [Min(1.5f)]
        [SerializeField] float closeUpDistanceInRadii = 6f;

        [Tooltip("Low over the bumped plane, so V is near grazing and the far side of every bump reflects below the surface. Placed by hand, not by the component.")]
        [SerializeField] Camera horizonCamera;

        [Tooltip("Shares the spheres' space, so it's shown only in Horizon and the spheres only outside it.")]
        [SerializeField] Renderer horizonPlane;

        [Tooltip("Placed by the component from the sphere below, so it re-centres whenever the sphere or the fill changes.")]
        [SerializeField] Camera sphereCamera;

        [Tooltip("Shown alone in the Sphere view. Any sphere from the grid; swap it to compare materials at the same framing.")]
        [SerializeField] Renderer centredSphere;

        [Tooltip("Sphere diameter as a fraction of the frame height. Below 1 leaves background all around the rim, which is the reference the sphere should vanish into.")]
        [Range(0.1f, 0.95f)]
        [SerializeField] float sphereFrameFill = 0.6f;

        static readonly int SkyColorId = Shader.PropertyToID("_SagaFurnaceSkyColor");

        SphericalHarmonicsL2 targetAmbient;
        bool environmentApplied;
        bool needsApply;
        Color filledReflectionColor;
        bool reflectionFilled;

        void OnEnable()
        {
            reflectionFilled = false;
            ApplyEnvironment();
            ApplyView();
        }

        // forceRenderingOff isn't saved with the scene, but a disabled furnace would otherwise leave things hidden until reload
        void OnDisable()
        {
            ShowEverything();
        }

        // deferred rather than applied here: OnValidate runs mid-deserialization, where touching other objects can warn or be lost
        void OnValidate()
        {
            needsApply = true;
        }

        void Update()
        {
            if (needsApply)
            {
                needsApply = false;
                ApplyEnvironment();
                ApplyView();
            }

            // HDRI mode owns the probe through Skybox ambient; forcing the furnace probe here would light the spheres white
            if (environment != SagaFurnaceEnvironment.Furnace) return;

            // a lighting bake or environment update can rewrite the ambient probe after load, so it's re-checked rather than trusted from the scene file
            if (environmentApplied && RenderSettings.ambientProbe != targetAmbient) RenderSettings.ambientProbe = targetAmbient;
        }

        void ApplyEnvironment()
        {
            if (environment == SagaFurnaceEnvironment.Hdri) ApplyHdri();
            else ApplyFurnace();
        }

        // each RenderSettings write is guarded because assigning, even the same value, can mark the scene dirty
        void ApplyFurnace()
        {
            if (skyMaterial == null || reflectionCubemap == null) return;

            // the picker is authored in sRGB; lighting adds in linear, so every consumer gets the linear value
            Color radiance = skyColor.linear;
            Shader.SetGlobalVector(SkyColorId, radiance);

            if (RenderSettings.skybox != skyMaterial) RenderSettings.skybox = skyMaterial;

            // SampleSH returns this L0 term for every normal, so a white Lambert surface receives exactly the sky radiance
            targetAmbient = new SphericalHarmonicsL2();
            targetAmbient.AddAmbientLight(radiance);
            // Custom uses the probe exactly as written; Skybox mode would let Unity re-derive it
            if (RenderSettings.ambientMode != AmbientMode.Custom) RenderSettings.ambientMode = AmbientMode.Custom;
            if (RenderSettings.ambientProbe != targetAmbient) RenderSettings.ambientProbe = targetAmbient;

            // with no reflection probes in the scene, every surface falls back to this cubemap for specular
            FillReflection(radiance);
            if (RenderSettings.defaultReflectionMode != DefaultReflectionMode.Custom) RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            if (RenderSettings.customReflectionTexture != reflectionCubemap) RenderSettings.customReflectionTexture = reflectionCubemap;
            if (RenderSettings.reflectionIntensity != 1f) RenderSettings.reflectionIntensity = 1f;

            // fog pulls far pixels toward its color, which would hide exactly the rim the test is looking for
            if (RenderSettings.fog) RenderSettings.fog = false;
            if (RenderSettings.sun != null) RenderSettings.sun = null;

            environmentApplied = true;
        }

        // fog and sun stay cleared from furnace mode, so the spheres see only the HDRI and the A/B stays fair
        void ApplyHdri()
        {
            if (hdriSkyMaterial == null || hdriReflection == null)
            {
                Debug.LogWarning("[SagaFurnace] HDRI mode needs both an HDRI sky material and an HDRI reflection cubemap", this);
                return;
            }

            if (RenderSettings.skybox != hdriSkyMaterial) RenderSettings.skybox = hdriSkyMaterial;

            // Skybox mode has Unity project the skybox into the 9 SH coefficients instead of using a hand-written probe
            if (RenderSettings.ambientMode != AmbientMode.Skybox) RenderSettings.ambientMode = AmbientMode.Skybox;

            // a custom texture rather than Skybox reflections: Unity's own capture is resolution-capped and regenerates on its own schedule
            if (RenderSettings.defaultReflectionMode != DefaultReflectionMode.Custom) RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            if (RenderSettings.customReflectionTexture != hdriReflection) RenderSettings.customReflectionTexture = hdriReflection;
            if (RenderSettings.reflectionIntensity != 1f) RenderSettings.reflectionIntensity = 1f;

            // recomputes the ambient probe from the new skybox; without it the probe keeps the furnace's white
            DynamicGI.UpdateEnvironment();
        }

        // one camera per view rather than one moved between poses, so no framing is ever overwritten and none can drift
        void ApplyView()
        {
            SetCameraEnabled(gridCamera, view == SagaFurnaceView.Grid);
            SetCameraEnabled(closeUpCamera, view == SagaFurnaceView.CloseUp);
            SetCameraEnabled(horizonCamera, view == SagaFurnaceView.Horizon);
            SetCameraEnabled(sphereCamera, view == SagaFurnaceView.Sphere);

            Camera viewCamera = view switch
            {
                SagaFurnaceView.CloseUp => closeUpCamera,
                SagaFurnaceView.Horizon => horizonCamera,
                SagaFurnaceView.Sphere => sphereCamera,
                _ => gridCamera,
            };
            if (viewCamera == null) Debug.LogWarning($"[SagaFurnace] No camera for the {view} view. Run Saga > Rebuild Furnace Scene.", this);

            ApplyVisibility();
            if (view == SagaFurnaceView.CloseUp && closeUpSphere != null && closeUpCamera != null) AimCloseUp();
            if (view == SagaFurnaceView.Sphere && centredSphere != null && sphereCamera != null) AimCentred();
        }

        // guarded like the RenderSettings writes, since toggling a component marks the scene dirty even when nothing changes
        static void SetCameraEnabled(Camera viewCamera, bool shouldRender)
        {
            if (viewCamera != null && viewCamera.enabled != shouldRender) viewCamera.enabled = shouldRender;
        }

        // forceRenderingOff rather than SetActive: it isn't serialized, so hiding doesn't edit the scene
        void ApplyVisibility()
        {
            bool horizon = view == SagaFurnaceView.Horizon;
            // neighbours would cover the background around the close-up rim; with no close-up sphere set, nothing is worth isolating
            Renderer isolated = view switch
            {
                SagaFurnaceView.CloseUp => closeUpSphere,
                SagaFurnaceView.Sphere => centredSphere,
                _ => null,
            };

            if (sphereGrid != null)
            {
                foreach (Renderer sphere in sphereGrid.GetComponentsInChildren<Renderer>(true))
                {
                    sphere.forceRenderingOff = horizon || (isolated != null && sphere != isolated);
                }
            }

            // the plane runs under the grid, so the sphere views would see it as a floor reflecting into nothing
            if (horizonPlane != null) horizonPlane.forceRenderingOff = !horizon;
        }

        void ShowEverything()
        {
            if (sphereGrid != null)
            {
                foreach (Renderer sphere in sphereGrid.GetComponentsInChildren<Renderer>(true)) sphere.forceRenderingOff = false;
            }
            if (horizonPlane != null) horizonPlane.forceRenderingOff = false;
        }

        // looks along +z like the grid camera, so the environment sits behind the sphere the same way in both views
        void AimCloseUp()
        {
            Bounds bounds = closeUpSphere.bounds;
            Vector3 centre = bounds.center;
            float radius = bounds.extents.x;
            float distance = radius * closeUpDistanceInRadii;
            Vector3 cameraPosition = centre - Vector3.forward * distance;

            // the silhouette is where a view ray grazes the sphere, at angle acos(r / d) from the camera axis seen from the centre, not at centre + r
            float towardCamera = radius / distance;
            float sideways = Mathf.Sqrt(1f - towardCamera * towardCamera);
            Vector3 silhouettePoint = centre + radius * (sideways * Vector3.right - towardCamera * Vector3.forward);

            Quaternion cameraRotation = Quaternion.LookRotation(silhouettePoint - cameraPosition, Vector3.up);
            Transform cameraTransform = closeUpCamera.transform;
            // guarded like the RenderSettings writes, since assigning a transform marks the scene dirty even when nothing moved
            if (cameraTransform.position != cameraPosition || cameraTransform.rotation != cameraRotation)
            {
                cameraTransform.SetPositionAndRotation(cameraPosition, cameraRotation);
            }
        }

        // a sphere on the camera axis projects to an exact circle whose radius on the image plane is tan of its angular radius, asin(r / d)
        void AimCentred()
        {
            Bounds bounds = centredSphere.bounds;
            Vector3 centre = bounds.center;
            float radius = bounds.extents.x;

            // the frame's half-height on the image plane is tan(fov / 2), so this is the angular radius that fills the requested fraction of it
            float halfFieldTangent = Mathf.Tan(sphereCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float angularRadius = Mathf.Atan(sphereFrameFill * halfFieldTangent);
            float distance = radius / Mathf.Sin(angularRadius);

            // along +z like the grid camera, so the same part of the environment sits behind the sphere in both views
            Vector3 cameraPosition = centre - Vector3.forward * distance;
            Quaternion cameraRotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            Transform cameraTransform = sphereCamera.transform;
            // guarded like the RenderSettings writes, since assigning a transform marks the scene dirty even when nothing moved
            if (cameraTransform.position != cameraPosition || cameraTransform.rotation != cameraRotation)
            {
                cameraTransform.SetPositionAndRotation(cameraPosition, cameraRotation);
            }
        }

        // reflectionIntensity can only scale, not tint, so a coloured sky needs the cubemap's pixels rewritten
        void FillReflection(Color radiance)
        {
            if (reflectionFilled && filledReflectionColor == radiance) return;
            if (!reflectionCubemap.isReadable)
            {
                Debug.LogWarning($"[SagaFurnace] {reflectionCubemap.name} isn't CPU-readable, so reflections stay at their stored colour. Run Saga > Rebuild Furnace Scene.", this);
                return;
            }

            int faceSize = reflectionCubemap.width;
            var pixels = new Color[faceSize * faceSize];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = radiance;
            for (int face = 0; face < 6; face++) reflectionCubemap.SetPixels(pixels, (CubemapFace)face);
            reflectionCubemap.Apply(false);

            filledReflectionColor = radiance;
            reflectionFilled = true;
        }
    }
}
