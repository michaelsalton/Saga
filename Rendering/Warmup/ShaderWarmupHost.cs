using UnityEngine;

namespace Saga.Rendering
{
    // a MonoBehaviour only for the frame tick and the shutdown callback; the state lives in ShaderWarmup
    [DisallowMultipleComponent]
    class ShaderWarmupHost : MonoBehaviour
    {
        void Update() => ShaderWarmup.Step();

        void OnDestroy() => ShaderWarmup.Shutdown();
    }
}
