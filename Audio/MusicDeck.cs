using UnityEngine;
using UnityEngine.Audio;

namespace Saga.Audio
{
    // two sources so one track can fade out while the next fades in
    [DisallowMultipleComponent]
    internal sealed class MusicDeck : MonoBehaviour
    {
        AudioSource incoming;
        AudioSource outgoing;
        // where the outgoing track's gain was when this fade began; a fade interrupted mid-way starts from there, not from full
        float outgoingStartGain;
        float fadeProgress = 1f;
        float fadeSeconds;

        public AudioResource Current => incoming.resource;

        void Awake()
        {
            incoming = CreateSource();
            outgoing = CreateSource();
            SagaMusic.Register(this);
        }

        AudioSource CreateSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.volume = 0f;
            // music has no place in the world, so no distance falloff or panning
            source.spatialBlend = 0f;
            // 0 is the most important; when more sources play than the engine has real voices, music is the last to be dropped
            source.priority = 0;
            // music carries on under the pause menu while the world is silenced
            source.ignoreListenerPause = true;
            source.outputAudioMixerGroup = SagaAudio.Group(AudioBus.Music);
            return source;
        }

        public void Play(AudioResource track, float seconds)
        {
            if (track == incoming.resource) return;
            // asking again for the track that's fading out turns it back around instead of restarting it from the top
            bool returning = track != null && track == outgoing.resource;
            // the track now playing becomes the one fading out; the other source is free, or nearly silent mid-fade, so it takes the new track
            (incoming, outgoing) = (outgoing, incoming);
            float startAngle = 0f;
            if (returning)
            {
                // resume the curve where the returning track's gain already is, so it rises from there with no dip
                startAngle = Mathf.Asin(Mathf.Clamp01(incoming.volume));
            }
            else
            {
                incoming.Stop();
                incoming.resource = track;
                incoming.volume = 0f;
                if (track != null) incoming.Play();
            }
            float startCosine = Mathf.Cos(startAngle);
            // scaled so cos(startAngle) reproduces the current gain on the first frame instead of jumping
            outgoingStartGain = startCosine > 0.001f ? outgoing.volume / startCosine : 0f;
            fadeSeconds = seconds;
            fadeProgress = startAngle / (Mathf.PI * 0.5f);
            // a zero-length fade still has to land on the end state this frame
            Update();
        }

        void Update()
        {
            if (fadeProgress >= 1f) return;
            // unscaled: the loading cover and pause menu hold timeScale at 0, and this fade runs under both
            fadeProgress = fadeSeconds > 0f ? Mathf.Min(1f, fadeProgress + Time.unscaledDeltaTime / fadeSeconds) : 1f;
            // equal power: cos² + sin² = 1, so the summed loudness holds steady; a linear fade sags 3 dB at the midpoint
            float angle = fadeProgress * Mathf.PI * 0.5f;
            incoming.volume = incoming.resource != null ? Mathf.Sin(angle) : 0f;
            outgoing.volume = outgoingStartGain * Mathf.Cos(angle);
            if (fadeProgress < 1f) return;
            outgoing.Stop();
            outgoing.resource = null;
        }
    }
}
