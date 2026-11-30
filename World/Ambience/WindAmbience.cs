using Saga.Audio;
using UnityEngine;

namespace Saga.World
{
    // a looping wind bed that swells with the gusts at the listener, read from the same gust field that bends the grass
    [AddComponentMenu("Saga/World/Wind Ambience")]
    [RequireComponent(typeof(AudioSource))]
    [DisallowMultipleComponent]
    public class WindAmbience : MonoBehaviour
    {
        [Tooltip("A seamless wind loop. Assigned to the AudioSource, which plays it looped and unpositioned.")]
        [SerializeField] AudioClip loop;
        [Tooltip("Volume in a lull and at the height of a gust.")]
        [SerializeField] Vector2 volumeRange = new(0.15f, 0.8f);
        [Tooltip("Pitch in a lull and at the height of a gust; a little higher reads as faster air.")]
        [SerializeField] Vector2 pitchRange = new(0.9f, 1.15f);
        [Tooltip("Wind Strength at which the loop reaches the volumes above; weaker wind is quieter, stronger is capped there.")]
        [Min(0.01f)]
        [SerializeField] float fullStrength = 0.15f;
        [Tooltip("Seconds the sound takes to follow a change in the gust, so it breathes instead of stepping.")]
        [Min(0f)]
        [SerializeField] float smoothing = 0.6f;

        AudioSource source;
        AudioListener listener;
        float intensity;
        float intensityVelocity;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            if (loop != null) source.clip = loop;
            source.loop = true;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            // the world's sounds, so pause silences it with everything else in the scene
            if (source.outputAudioMixerGroup == null) source.outputAudioMixerGroup = SagaAudio.Group(AudioBus.Sfx);
        }

        void OnEnable()
        {
            if (source.clip != null) source.Play();
        }

        void Update()
        {
            var wind = SagaWind.Current;
            if (wind == null || source.clip == null)
            {
                source.volume = 0f;
                return;
            }
            // the listener moves with the camera; found again if the one it had was destroyed with a scene change
            if (listener == null || !listener.isActiveAndEnabled) listener = FindAnyObjectByType<AudioListener>();
            Vector3 at = listener != null ? listener.transform.position : transform.position;

            // the gust picks the place between lull and gust; the wind's overall strength scales the whole bed
            float target = Mathf.Clamp01(wind.GustAt(at) * 0.5f);
            intensity = Mathf.SmoothDamp(intensity, target, ref intensityVelocity, smoothing);
            source.volume = Mathf.Lerp(volumeRange.x, volumeRange.y, intensity) * Mathf.Clamp01(wind.Strength / fullStrength);
            source.pitch = Mathf.Lerp(pitchRange.x, pitchRange.y, intensity);
        }
    }
}
