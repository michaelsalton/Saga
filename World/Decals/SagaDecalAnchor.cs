using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // marks an object that decal rules gather around: grime along a building's base, oil under a parked car; the box is in this transform's local space, like a BoxCollider
    [AddComponentMenu("Saga/World/Decal Anchor")]
    public class SagaDecalAnchor : MonoBehaviour
    {
        public enum Shape { Perimeter, Underneath }

        [Tooltip("Names of Decal Placer rules with Source set to Anchors that place decals here. Only placers whose area contains this anchor bake it.")]
        [SerializeField] List<string> ruleNames = new List<string>();

        [Tooltip("Perimeter walks the box's four sides at its base: wall grime, debris along kerbs. Underneath fills the box's footprint: oil under cars.")]
        [SerializeField] Shape shape = Shape.Perimeter;

        [Tooltip("Local centre of the box. Fit To Renderers in the context menu sets it and Size from the meshes below.")]
        [SerializeField] Vector3 center = Vector3.zero;

        [SerializeField] Vector3 size = Vector3.one;

        [Tooltip("Metres the footprint grows outward before candidates are placed. On a perimeter, how far from the wall ground decals sit.")]
        [Min(0f)]
        [SerializeField] float padding = 0.25f;

        public Shape AnchorShape => shape;

        public float Padding => padding;

        public bool Lists(SagaDecalPlacer.Rule rule) => ruleNames.Contains(rule.name);

        // footprint corners at the box's base in world space, grown by padding and in order around the box, so consecutive pairs are its sides
        public Vector3[] FootprintCorners()
        {
            Vector2 halfFootprint = PaddedHalfFootprint();
            float bottom = center.y - size.y * 0.5f;
            return new[]
            {
                transform.TransformPoint(new Vector3(center.x - halfFootprint.x, bottom, center.z - halfFootprint.y)),
                transform.TransformPoint(new Vector3(center.x + halfFootprint.x, bottom, center.z - halfFootprint.y)),
                transform.TransformPoint(new Vector3(center.x + halfFootprint.x, bottom, center.z + halfFootprint.y)),
                transform.TransformPoint(new Vector3(center.x - halfFootprint.x, bottom, center.z + halfFootprint.y)),
            };
        }

        // padding is in metres, so it's divided out of the local scale before it's added to the local box
        Vector2 PaddedHalfFootprint()
        {
            Vector3 scale = transform.lossyScale;
            return new Vector2(
                size.x * 0.5f + padding / Mathf.Max(Mathf.Abs(scale.x), 1e-4f),
                size.z * 0.5f + padding / Mathf.Max(Mathf.Abs(scale.z), 1e-4f));
        }

        void Reset() => FitToRenderers();

        // the local box around every renderer below, measured from each mesh's own bounds so a rotated building doesn't get a bloated world-axis box
        [ContextMenu("Fit To Renderers")]
        void FitToRenderers()
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            bool hasBounds = false;
            var localBounds = new Bounds();
            foreach (Renderer meshRenderer in renderers)
            {
                Bounds rendererBounds = meshRenderer.localBounds;
                Matrix4x4 rendererToAnchor = transform.worldToLocalMatrix * meshRenderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    // each bit of the corner index picks min or max on one axis
                    var cornerPosition = new Vector3(
                        (corner & 1) == 0 ? rendererBounds.min.x : rendererBounds.max.x,
                        (corner & 2) == 0 ? rendererBounds.min.y : rendererBounds.max.y,
                        (corner & 4) == 0 ? rendererBounds.min.z : rendererBounds.max.z);
                    Vector3 anchorPosition = rendererToAnchor.MultiplyPoint3x4(cornerPosition);
                    if (!hasBounds) localBounds = new Bounds(anchorPosition, Vector3.zero);
                    else localBounds.Encapsulate(anchorPosition);
                    hasBounds = true;
                }
            }
            center = localBounds.center;
            size = localBounds.size;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 1f);
            Gizmos.DrawWireCube(center, size);
            Gizmos.matrix = Matrix4x4.identity;
            Vector3[] corners = FootprintCorners();
            // the padded footprint candidates are placed on
            for (int i = 0; i < 4; i++) Gizmos.DrawLine(corners[i], corners[(i + 1) % 4]);
        }
    }
}
