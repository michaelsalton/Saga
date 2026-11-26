using UnityEngine;
using UnityEngine.Audio;

namespace Saga.Audio
{
    // a scene without one keeps whatever is playing; one with no track fades music out
    [DisallowMultipleComponent]
    public class SceneMusic : MonoBehaviour
    {
        // a looping AudioClip; an Audio Random Container works too if it's set to play continuously
        [SerializeField] AudioResource track;
        [Min(0f)]
        [SerializeField] float fadeSeconds = SagaMusic.DefaultFadeSeconds;

        // Start runs after activation while the loading cover is still up, so the crossfade begins behind it
        void Start() => SagaMusic.Play(track, fadeSeconds);
    }
}
