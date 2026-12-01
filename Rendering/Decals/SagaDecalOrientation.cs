using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // placement tools think in "up is the surface normal", but a DecalProjector shoots along its own +Z, so it sits on a surface when +Z points into it
    public static class SagaDecalOrientation
    {
        // tips +Z onto -up and +Y onto the old forward, so the heading becomes the texture's up
        static readonly Quaternion UprightToProjecting = Quaternion.Euler(90f, 0f, 0f);

        public static bool Projects(GameObject gameObject) => gameObject.GetComponent<DecalProjector>() != null;

        // the rotation a projector needs to stand where an upright object with this rotation would
        public static Quaternion FromUpright(Quaternion upright) => upright * UprightToProjecting;

        // the axis that points away from the surface the object rests on
        public static Vector3 SurfaceAxis(Transform transform) => Projects(transform.gameObject) ? -transform.forward : transform.up;
    }
}
