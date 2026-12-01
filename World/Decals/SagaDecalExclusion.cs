using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // keeps baked decals out of a box: plazas, interiors, story set pieces; the box is in this transform's local space, like a BoxCollider
    [AddComponentMenu("Saga/World/Decal Exclusion")]
    public class SagaDecalExclusion : MonoBehaviour
    {
        [SerializeField] Vector3 center = Vector3.zero;

        [SerializeField] Vector3 size = new Vector3(10f, 10f, 10f);

        [Tooltip("Names of the Decal Placer rules kept out. Empty keeps out every rule.")]
        [SerializeField] List<string> onlyRules = new List<string>();

        // tested against where the decal lands, so the box has to reach the surface, not just sit above it
        public bool Blocks(SagaDecalPlacer.Rule rule, Vector3 worldPosition)
        {
            if (onlyRules.Count > 0 && !onlyRules.Contains(rule.name)) return false;
            Vector3 local = transform.InverseTransformPoint(worldPosition) - center;
            return Mathf.Abs(local.x) <= size.x * 0.5f && Mathf.Abs(local.y) <= size.y * 0.5f && Mathf.Abs(local.z) <= size.z * 0.5f;
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.25f, 0.2f, 0.6f);
            Gizmos.DrawWireCube(center, size);
        }
    }
}
