using UnityEngine;

namespace Saga.Gameplay
{
    // Gameplay can't reference UI, so the loader reaches whatever draws the cover through this
    public abstract class SceneCover : MonoBehaviour
    {
        // completes once the cover is fully opaque
        public abstract Awaitable ShowAsync();

        // completes once the cover is fully gone
        public abstract Awaitable HideAsync();

        // completes when the player dismisses the cover
        public abstract Awaitable WaitForContinueAsync();
    }
}
