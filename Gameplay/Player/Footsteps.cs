using Saga.Audio;
using Saga.World;
using UnityEngine;
using UnityEngine.Audio;

namespace Saga.Gameplay
{
    // its own stride counter rather than HeadBob's, which stops advancing when head bob is turned off in settings
    [RequireComponent(typeof(PlayerMotor))]
    [DisallowMultipleComponent]
    public class Footsteps : MonoBehaviour
    {
        // the last step's tail is often still ringing when the next one starts
        const int VoiceCount = 2;
        // beyond the bottom of the capsule, so slopes and step-downs the controller is riding over still find ground
        const float GroundProbeSlack = 0.3f;

        [SerializeField] FootstepTable table;
        // meters walked per footstep; HeadBob's default too, so steps land on the bob's dips
        [Range(0.3f, 2.5f)]
        [SerializeField] float strideLength = 1.2f;
        // below this the player is shuffling into place, not walking
        [Min(0f)]
        [SerializeField] float minimumSpeed = 0.5f;
        [Range(0f, 1f)]
        [SerializeField] float crouchVolume = 0.5f;
        // fall speed in m/s under which touchdown is a curb, not a landing
        [Min(0f)]
        [SerializeField] float minimumLandingSpeed = 2f;
        // fall speed that plays the landing at full volume
        [Min(0f)]
        [SerializeField] float fullLandingSpeed = 8f;
        [SerializeField] LayerMask groundLayers = ~0;

        readonly AudioSource[] voices = new AudioSource[VoiceCount];
        PlayerMotor motor;
        CharacterController controller;
        int nextVoice;
        float distanceSinceStep;

        void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            controller = GetComponent<CharacterController>();
            for (int i = 0; i < VoiceCount; i++)
            {
                var voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                // the listener rides on this body, so position would add nothing but a pan wobble as the head turns
                voice.spatialBlend = 0f;
                voice.outputAudioMixerGroup = SagaAudio.Group(AudioBus.Sfx);
                voices[i] = voice;
            }
            distanceSinceStep = strideLength * 0.5f;
        }

        void OnEnable() => motor.Landed += OnLanded;

        void OnDisable() => motor.Landed -= OnLanded;

        void Update()
        {
            if (table == null) return;
            Vector3 velocity = motor.Velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed < minimumSpeed)
            {
                // primed half a stride, so the first step after standing still comes quickly instead of a full stride late
                distanceSinceStep = strideLength * 0.5f;
                return;
            }
            // airborne pauses the count without resetting it: isGrounded flickers on slopes, and a reset there would swallow steps
            if (!motor.IsGrounded) return;
            // scaled time: steps follow the simulation, so a paused game takes none
            distanceSinceStep += speed * Time.deltaTime;
            if (distanceSinceStep < strideLength) return;
            distanceSinceStep -= strideLength;
            var surface = FindSurface();
            Play(surface.step, surface.volume * (motor.IsCrouching ? crouchVolume : 1f));
        }

        void OnLanded(float impactSpeed)
        {
            if (table == null || impactSpeed < minimumLandingSpeed) return;
            var surface = FindSurface();
            float impact = Mathf.InverseLerp(minimumLandingSpeed, fullLandingSpeed, impactSpeed);
            // half volume at the softest landing that counts, so a small hop is still heard
            Play(surface.land != null ? surface.land : surface.step, surface.volume * Mathf.Lerp(0.5f, 1f, impact));
            // the landing is this stride's footfall
            distanceSinceStep = 0f;
        }

        FootstepTable.Surface FindSurface()
        {
            // a ray that starts inside the player's own capsule doesn't hit it, so the controller never answers for the ground
            Vector3 origin = controller.bounds.center;
            float distance = controller.bounds.extents.y + GroundProbeSlack;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, distance, groundLayers, QueryTriggerInteraction.Ignore)) return table.Find(null);
            return table.Find(SurfaceMaterial(hit));
        }

        static Material SurfaceMaterial(RaycastHit hit)
        {
            // a terrain chunk's own material is the terrain shader; the layer underfoot has to come from the terrain itself
            var terrain = hit.collider.GetComponentInParent<SagaTerrain>();
            if (terrain != null) return terrain.SampleDominantLayerMaterial(hit.point);
            // first material only; a multi-material mesh would need the hit triangle's submesh to pick the right one
            var surfaceRenderer = hit.collider.GetComponentInParent<Renderer>();
            return surfaceRenderer != null ? surfaceRenderer.sharedMaterial : null;
        }

        void Play(AudioResource sound, float volume)
        {
            if (sound == null) return;
            var voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % VoiceCount;
            voice.resource = sound;
            voice.volume = volume;
            voice.Play();
        }
    }
}
