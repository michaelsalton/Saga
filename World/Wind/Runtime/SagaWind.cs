using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Saga.World
{
    // values must match the SAGA_WIND_VIEW_ defines in WindView.shader
    public enum SagaWindDebugView
    {
        Off = 0,
        Noise = 1,
        Gust = 2,
    }

    // publishes the global wind uniforms consumed by ShaderLibrary/Wind.hlsl; one per scene
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Wind")]
    [DisallowMultipleComponent]
    public class SagaWind : MonoBehaviour
    {
        [Tooltip("Direction the wind blows toward, as a compass angle in world XZ (degrees).")]
        [Range(0f, 360f)]
        [SerializeField] float windAngle = 45f;

        [Tooltip("Metres the top of a plant leans downwind in average wind. 0 is still air for the lean.")]
        [Range(0f, 1f)]
        [SerializeField] float strength = 0.15f;

        [Header("Gusts")]
        [Tooltip("How much gusts and lulls vary the wind. 0 = uniform everywhere, 1 = lulls go fully still and gusts double it.")]
        [Range(0f, 1f)]
        [SerializeField] float gustiness = 0.6f;

        [Tooltip("Metres per noise cell of the gust field -- roughly the size of one gust patch.")]
        [Range(1f, 40f)]
        [SerializeField] float gustScale = 8f;

        [Tooltip("Metres per second the gust patches travel downwind.")]
        [Range(0f, 10f)]
        [SerializeField] float gustSpeed = 2f;

        [Header("Sway")]
        [Tooltip("Rocking cycles per second of the whole plant around its lean.")]
        [Range(0f, 3f)]
        [SerializeField] float swayFrequency = 0.4f;

        [Header("Branches")]
        [Tooltip("Metres the outer canopy swings side to side in average wind.")]
        [Range(0f, 0.3f)]
        [SerializeField] float branchAmplitude = 0.03f;

        [Tooltip("Branch swing cycles per second.")]
        [Range(0f, 5f)]
        [SerializeField] float branchFrequency = 1.1f;

        [Header("Editor")]
        [Tooltip("Animate in the scene view without entering Play mode.")]
        [SerializeField] bool animateInEditor = true;

        [Header("Debug")]
        [Tooltip("Paints the gust field over everything in view. Noise is the raw fBm, Gust the multiplier every wind layer receives (blue lull, green average, red gust).")]
        [SerializeField] SagaWindDebugView debugView = SagaWindDebugView.Off;

        [Tooltip("Metres per debug cell; each cell shows the field at its centre.")]
        [Range(0.25f, 10f)]
        [SerializeField] float debugCellSize = 1f;

        [Range(0f, 1f)]
        [SerializeField] float debugOpacity = 0.7f;

        SagaWindDebugPass debugPass;

        // second sway wave runs at sqrt(3) times the first, so the two never line up and the rock never repeats
        const double SecondarySwayRatio = 1.7320508;

        static readonly int DirectionID        = Shader.PropertyToID("_WindDirection");
        static readonly int StrengthID         = Shader.PropertyToID("_WindStrength");
        static readonly int GustinessID        = Shader.PropertyToID("_WindGustiness");
        static readonly int GustScaleID        = Shader.PropertyToID("_WindGustScale");
        static readonly int GustOffsetID       = Shader.PropertyToID("_WindGustOffset");
        static readonly int PhasesID           = Shader.PropertyToID("_WindPhases");
        static readonly int BranchAmplitudeID  = Shader.PropertyToID("_WindBranchAmplitude");
        static readonly int GustOffsetPreviousID    = Shader.PropertyToID("_WindGustOffsetPrevious");
        static readonly int PhasesPreviousID        = Shader.PropertyToID("_WindPhasesPrevious");

        // what the last Publish sent, which becomes the "previous" globals on the next one
        Vector4 publishedGustOffset, publishedPhases;
        bool hasPublished;

        // one integrated phase per layer: time * frequency snaps when frequency changes, and a shared phase times a non-integer ratio jumps at every wrap
        double swayPhase, secondarySwayPhase, branchPhase;
        double gustOffsetX, gustOffsetZ;
        double lastTime;

        // the scene's wind, for code that needs it on the CPU (ambience); the last one enabled wins, as with the shader globals
        public static SagaWind Current { get; private set; }

        public float Strength => strength;

        // with domain reload off, a destroyed wind from the last Play session would still be here
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        // a C# copy of SagaWindGustAt in Wind.hlsl: 0 in a lull, 2 in a gust, 1 on average, so sound follows the same gusts the grass shows
        public float GustAt(Vector3 position)
        {
            float scale = Mathf.Max(gustScale, 0.01f);
            var uv = new Vector2((position.x - (float)gustOffsetX) / scale, (position.z - (float)gustOffsetZ) / scale);
            float noise = WindNoise.Fbm(uv, 2, 0.5f) * 0.5f + 0.5f;
            // fBm clusters tightly around 0.5, so it's stretched the same way the shader stretches it
            float gust01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, noise));
            return Mathf.Lerp(1f, gust01 * 2f, gustiness);
        }

        void OnEnable()
        {
            Current = this;
            lastTime = Now();
            // the first frame has no past, so it reports no motion rather than a jump from wherever the globals were left
            hasPublished = false;
            Publish();
            RenderPipelineManager.beginCameraRendering += EnqueueDebugPass;
#if UNITY_EDITOR
            EditorApplication.update += EditorTick;
#endif
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            RenderPipelineManager.beginCameraRendering -= EnqueueDebugPass;
            debugPass?.Dispose();
            debugPass = null;
#if UNITY_EDITOR
            EditorApplication.update -= EditorTick;
#endif
            // every layer's amplitude at zero leaves each vertex exactly where the mesh put it
            Shader.SetGlobalFloat(StrengthID, 0f);
            Shader.SetGlobalFloat(BranchAmplitudeID, 0f);
        }

        void OnValidate()
        {
            if (isActiveAndEnabled) Publish();
        }

        void Update()
        {
            if (Application.isPlaying) { Integrate(); Publish(); }
        }

        static double Now()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) return EditorApplication.timeSinceStartup;
#endif
            return Time.timeAsDouble;
        }

        // phases are in cycles, and the shader's waves repeat every cycle, so dropping whole cycles is invisible
        static double Advance(double phase, double frequency, double deltaTime)
        {
            return (phase + frequency * deltaTime) % 1.0;
        }

        void Integrate()
        {
            double now = Now();
            double deltaTime = now - lastTime;
            lastTime = now;

            // a domain reload or a long editor pause can hand us a huge or negative delta
            if (deltaTime <= 0.0 || deltaTime > 1.0) return;

            swayPhase = Advance(swayPhase, swayFrequency, deltaTime);
            secondarySwayPhase = Advance(secondarySwayPhase, swayFrequency * SecondarySwayRatio, deltaTime);
            branchPhase = Advance(branchPhase, branchFrequency, deltaTime);

            double radians = windAngle * Mathf.Deg2Rad;
            gustOffsetX += System.Math.Sin(radians) * gustSpeed * deltaTime;
            gustOffsetZ += System.Math.Cos(radians) * gustSpeed * deltaTime;
        }

        void Publish()
        {
            float radians = windAngle * Mathf.Deg2Rad;
            Shader.SetGlobalVector(DirectionID, new Vector4(Mathf.Sin(radians), Mathf.Cos(radians), 0f, 0f));
            Shader.SetGlobalFloat(StrengthID, strength);
            Shader.SetGlobalFloat(GustinessID, gustiness);
            Shader.SetGlobalFloat(GustScaleID, gustScale);
            var gustOffset = new Vector4((float)gustOffsetX, (float)gustOffsetZ, 0f, 0f);
            var phases = new Vector4((float)swayPhase, (float)secondarySwayPhase, (float)branchPhase, 0f);
            if (!hasPublished)
            {
                publishedGustOffset = gustOffset;
                publishedPhases = phases;
                hasPublished = true;
            }
            // a phase that wrapped from 0.99 to 0.01 is still right: every wave repeats each cycle, so both evaluate to neighbouring points on the same curve
            Shader.SetGlobalVector(GustOffsetPreviousID, publishedGustOffset);
            Shader.SetGlobalVector(PhasesPreviousID, publishedPhases);
            Shader.SetGlobalVector(GustOffsetID, gustOffset);
            Shader.SetGlobalVector(PhasesID, phases);
            publishedGustOffset = gustOffset;
            publishedPhases = phases;
            Shader.SetGlobalFloat(BranchAmplitudeID, branchAmplitude);
        }

        // URP empties each renderer's pass queue every frame, so the pass is re-added for every camera every frame
        void EnqueueDebugPass(ScriptableRenderContext context, Camera camera)
        {
            if (debugView == SagaWindDebugView.Off) return;
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;

            ScriptableRenderer renderer = DebugRendererFor(camera);
            if (renderer == null) return;

            debugPass ??= new SagaWindDebugPass();
            if (debugPass.Setup(debugView, debugCellSize, debugOpacity)) renderer.EnqueuePass(debugPass);
        }

        static ScriptableRenderer DebugRendererFor(Camera camera)
        {
            // URP draws the scene view with the pipeline's default renderer whatever the camera's own data says
            if (camera.cameraType != CameraType.SceneView && camera.TryGetComponent(out UniversalAdditionalCameraData cameraData))
            {
                // an overlay camera draws over its base, which already shows the field
                if (cameraData.renderType == CameraRenderType.Overlay) return null;
                return cameraData.scriptableRenderer;
            }

            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline) return null;
            return pipeline.scriptableRenderer;
        }

#if UNITY_EDITOR
        void EditorTick()
        {
            if (Application.isPlaying) return;

            Integrate();
            Publish();

            // the scene view only redraws when something is dirty, and shader globals don't count; the debug view scrolls even in still air
            if (animateInEditor && (strength > 0.0001f || branchAmplitude > 0.0001f || debugView != SagaWindDebugView.Off))
                SceneView.RepaintAll();
        }
#endif
    }
}
