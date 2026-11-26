using UnityEngine;
using UnityEngine.Audio;

namespace Saga.Audio
{
    public static class SagaMusic
    {
        public const float DefaultFadeSeconds = 2f;

        static MusicDeck deck;

        // with domain reload off, last session's destroyed deck would still be referenced
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => deck = null;

        internal static void Register(MusicDeck musicDeck) => deck = musicDeck;

        // the track playing or fading in; null when music is silent or fading out to silence
        public static AudioResource Current => deck != null ? deck.Current : null;

        // the same track again does nothing, so two scenes sharing music carry it across the load without a restart
        public static void Play(AudioResource track, float fadeSeconds = DefaultFadeSeconds)
        {
            if (deck != null) deck.Play(track, fadeSeconds);
        }

        public static void Stop(float fadeSeconds = DefaultFadeSeconds) => Play(null, fadeSeconds);
    }
}
