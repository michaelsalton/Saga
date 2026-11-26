using System;
using UnityEngine;

namespace Saga.Gameplay
{
    // whoever plays a sound posts its caption here; the HUD decides whether the player wants it shown
    public static class Captions
    {
        // the caption and how long its sound lasts in seconds, 0 when unknown
        public static event Action<Caption, float> Posted;

        // with domain reload off, last session's HUD would still be subscribed
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Posted = null;

        public static void Post(Caption caption, float seconds = 0f)
        {
            if (caption != null) Posted?.Invoke(caption, seconds);
        }

        // plays and captions in one call, so the caption's time always matches the clip that played
        public static void Play(AudioSource source, AudioClip clip, Caption caption)
        {
            if (source == null || clip == null) return;
            source.PlayOneShot(clip);
            // pitch stretches playback: at 0.5 a clip lasts twice its length
            Post(caption, clip.length / Mathf.Max(0.01f, Mathf.Abs(source.pitch)));
        }
    }
}
