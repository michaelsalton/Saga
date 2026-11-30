using Saga.Audio;
using UnityEngine;

namespace Saga.World
{
    // a water loop that follows the listener to the nearest shore, louder as they get close, muffled once their head goes under
    [AddComponentMenu("Saga/World/Water Ambience")]
    [RequireComponent(typeof(AudioSource))]
    [DisallowMultipleComponent]
    public class WaterAmbience : MonoBehaviour
    {
        [Tooltip("A seamless lapping or stream loop. Assigned to the AudioSource, which plays it looped from the nearest water.")]
        [SerializeField] AudioClip loop;
        [Tooltip("Metres from the water at which the loop is at full volume.")]
        [Min(0f)]
        [SerializeField] float fullVolumeDistance = 2f;
        [Tooltip("Metres from the water beyond which it can't be heard.")]
        [Min(0.1f)]
        [SerializeField] float silentDistance = 25f;
        [Range(0f, 1f)]
        [SerializeField] float volume = 0.6f;
        [Tooltip("Low-pass cutoff in Hz while the listener is under the surface.")]
        [SerializeField] float underwaterCutoff = 700f;

        const float OpenCutoff = 22000f;

        AudioSource source;
        AudioLowPassFilter lowPass;
        AudioListener listener;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            if (loop != null) source.clip = loop;
            source.loop = true;
            source.playOnAwake = false;
            // positioned, so it pans toward the shore; the volume curve below handles distance, so Unity's own rolloff stays out of the way
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1000f;
            source.maxDistance = 1001f;
            if (source.outputAudioMixerGroup == null) source.outputAudioMixerGroup = SagaAudio.Group(AudioBus.Sfx);
            lowPass = GetComponent<AudioLowPassFilter>();
            if (lowPass == null) lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        }

        void OnEnable()
        {
            if (source.clip != null) source.Play();
        }

        void Update()
        {
            if (listener == null || !listener.isActiveAndEnabled) listener = FindAnyObjectByType<AudioListener>();
            if (listener == null || source.clip == null)
            {
                source.volume = 0f;
                return;
            }

            Vector3 ear = listener.transform.position;
            var water = SagaWaterBody.Nearest(ear, out Vector3 nearest);
            if (water == null)
            {
                source.volume = 0f;
                return;
            }

            // the source sits on the nearest bit of water, so turning the head swings the sound the right way
            transform.position = nearest;
            float distance = Vector3.Distance(ear, nearest);
            float closeness = 1f - Mathf.InverseLerp(fullVolumeDistance, silentDistance, distance);
            source.volume = volume * closeness * closeness;

            // under the surface of the water directly above: the same test the underwater pass uses
            var above = SagaWaterBody.Above(ear);
            bool underwater = above != null && ear.y < above.SurfaceHeight;
            lowPass.cutoffFrequency = underwater ? underwaterCutoff : OpenCutoff;
        }
    }
}
