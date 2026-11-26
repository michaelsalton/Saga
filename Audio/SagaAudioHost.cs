using UnityEngine;

namespace Saga.Audio
{
    // exists for its Start: the first moment a mixer value set from code is known to stick
    [DisallowMultipleComponent]
    internal sealed class SagaAudioHost : MonoBehaviour
    {
        void Start() => SagaAudio.OnFirstFrame();
    }
}
