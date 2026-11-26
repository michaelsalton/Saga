using UnityEngine;

namespace Saga.World
{
    // a flat ring of a few huge triangles from the edge of a water mesh out toward the horizon, so the far edge is distant enough for light fog to hide it
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Saga/World/Water Skirt")]
    [DisallowMultipleComponent]
    public class SagaWaterSkirt : MonoBehaviour
    {
        [Tooltip("The water mesh to surround. The skirt starts at its world bounds and sits at their height. Static water only: with Gerstner waves on, use SagaWaterGrid's ringCount instead.")]
        [SerializeField] Renderer innerWater;

        [Tooltip("Metres from the inner water's centre to the skirt's outer edge. The camera's far clip plane has to reach this far.")]
        [Min(1f)]
        [SerializeField] float outerExtent = 20000f;

        Mesh mesh;
        Bounds builtBounds;
        Matrix4x4 builtTransform;
        bool dirty = true;

        void OnEnable()
        {
            dirty = true;
        }

        void OnValidate()
        {
            dirty = true;
        }

        void Update()
        {
            if (innerWater == null) return;
            // moving or rescaling either object changes where the hole has to be in this object's local space
            bool moved = innerWater.bounds != builtBounds || transform.localToWorldMatrix != builtTransform;
            if (dirty || moved) Rebuild();
        }

        void OnDestroy()
        {
            if (mesh != null) DestroyImmediate(mesh);
        }

        void Rebuild()
        {
            dirty = false;
            builtBounds = innerWater.bounds;
            builtTransform = transform.localToWorldMatrix;

            if (mesh == null)
            {
                mesh = new Mesh { name = "Saga Water Skirt", hideFlags = HideFlags.DontSave };
            }

            Vector3 center = builtBounds.center;
            Vector3 innerHalf = builtBounds.extents;
            float outerHalf = Mathf.Max(outerExtent, innerHalf.x, innerHalf.z);

            // corners walk clockwise seen from above, inner square first, then the outer square in the same order
            var worldCorners = new Vector3[]
            {
                new Vector3(center.x - innerHalf.x, center.y, center.z - innerHalf.z),
                new Vector3(center.x - innerHalf.x, center.y, center.z + innerHalf.z),
                new Vector3(center.x + innerHalf.x, center.y, center.z + innerHalf.z),
                new Vector3(center.x + innerHalf.x, center.y, center.z - innerHalf.z),
                new Vector3(center.x - outerHalf, center.y, center.z - outerHalf),
                new Vector3(center.x - outerHalf, center.y, center.z + outerHalf),
                new Vector3(center.x + outerHalf, center.y, center.z + outerHalf),
                new Vector3(center.x + outerHalf, center.y, center.z - outerHalf),
            };

            var positions = new Vector3[worldCorners.Length];
            for (int i = 0; i < worldCorners.Length; i++)
            {
                positions[i] = transform.InverseTransformPoint(worldCorners[i]);
            }

            var indices = new int[4 * 6];
            for (int side = 0; side < 4; side++)
            {
                int inner = side;
                int innerNext = (side + 1) % 4;
                int outer = side + 4;
                int outerNext = innerNext + 4;
                // clockwise seen from above, Unity's front face
                indices[side * 6 + 0] = inner;
                indices[side * 6 + 1] = outer;
                indices[side * 6 + 2] = outerNext;
                indices[side * 6 + 3] = inner;
                indices[side * 6 + 4] = outerNext;
                indices[side * 6 + 5] = innerNext;
            }

            mesh.Clear();
            mesh.vertices = positions;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
    }
}
