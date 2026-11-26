using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.World
{
    // builds the camera-following LOD grid that Saga/Water's Gerstner waves displace; the shader places it around whichever camera is rendering
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter))]
    [AddComponentMenu("Saga/World/Water Grid")]
    [DisallowMultipleComponent]
    public class SagaWaterGrid : MonoBehaviour
    {
        [Tooltip("Metres between vertices in the innermost ring, around the camera. Waves shorter than about 4x this lose their shape near the camera.")]
        [Range(0.05f, 2f)]
        [SerializeField] float baseSpacing = 0.25f;

        [Tooltip("Quads across each ring. Every ring has the same count at double the previous ring's spacing. Rounded to a multiple of 4.")]
        [Range(16, 256)]
        [SerializeField] int ringResolution = 64;

        [Tooltip("Rings around the innermost one. Each doubles the spacing and the extent, so the grid reaches baseSpacing * ringResolution / 2 * 2^ringCount metres from the camera.")]
        [Range(1, 14)]
        [SerializeField] int ringCount = 10;

        // big enough that the renderer is never culled; the shader moves the grid to the camera, so its real bounds follow the view
        const float CullingBoundsSize = 1e6f;

        Mesh mesh;
        bool dirty = true;

        void OnEnable()
        {
            dirty = true;
        }

        void OnValidate()
        {
            // the hole in each ring is half its width, and both need whole quads
            ringResolution = Mathf.Max(16, ringResolution / 4 * 4);
            dirty = true;
        }

        void Update()
        {
            if (dirty) Rebuild();
        }

        void OnDestroy()
        {
            if (mesh != null) DestroyImmediate(mesh);
        }

        void Rebuild()
        {
            dirty = false;
            if (mesh == null)
            {
                mesh = new Mesh { name = "Saga Water Grid", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            }

            var positions = new List<Vector3>();
            var ringData = new List<Vector2>();
            var gridData = new List<Vector2>();
            var indices = new List<int>();

            int halfResolution = ringResolution / 2;
            int rowLength = ringResolution + 1;

            for (int ring = 0; ring <= ringCount; ring++)
            {
                float spacing = baseSpacing * (1 << ring);
                float extent = halfResolution * spacing;
                // the finer ring inside covers the middle half of this one
                int holeHalfWidth = ring == 0 ? 0 : halfResolution / 2;
                int firstVertex = positions.Count;

                for (int row = -halfResolution; row <= halfResolution; row++)
                {
                    for (int column = -halfResolution; column <= halfResolution; column++)
                    {
                        positions.Add(new Vector3(column * spacing, 0f, row * spacing));
                        ringData.Add(new Vector2(spacing, extent));
                        gridData.Add(new Vector2(baseSpacing, 0f));
                    }
                }

                for (int row = -halfResolution; row < halfResolution; row++)
                {
                    for (int column = -halfResolution; column < halfResolution; column++)
                    {
                        bool insideHole = column >= -holeHalfWidth && column < holeHalfWidth && row >= -holeHalfWidth && row < holeHalfWidth;
                        if (insideHole) continue;

                        int corner = firstVertex + (row + halfResolution) * rowLength + (column + halfResolution);
                        int cornerRight = corner + 1;
                        int cornerUp = corner + rowLength;
                        int cornerUpRight = cornerUp + 1;
                        // clockwise seen from above, Unity's front face
                        indices.Add(corner);
                        indices.Add(cornerUp);
                        indices.Add(cornerUpRight);
                        indices.Add(corner);
                        indices.Add(cornerUpRight);
                        indices.Add(cornerRight);
                    }
                }
            }

            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetUVs(0, ringData);
            mesh.SetUVs(1, gridData);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * CullingBoundsSize);

            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
    }
}
