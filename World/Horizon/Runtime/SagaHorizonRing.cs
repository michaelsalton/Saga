using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.World
{
    // a ring of distant hills around this object, its skyline drawn from noise, so the sky's horizon line is never seen past the terrain edge
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Saga/World/Horizon Ring")]
    [DisallowMultipleComponent]
    public class SagaHorizonRing : MonoBehaviour
    {
        [Tooltip("Metres from this object to the ring. The camera's far clip plane has to reach this far. Larger rings shift less as the player walks, so they read as farther away.")]
        [Min(10f)]
        [SerializeField] float radius = 6000f;

        [Tooltip("Columns around the full circle.")]
        [Range(16, 4096)]
        [SerializeField] int segments = 768;

        [Tooltip("Lowest skyline, in degrees above this object's height. Place the object at about eye height. A player standing h metres above it sees the skyline drop by atan(h / radius), so keep this above that or the horizon line shows over the lowest hills.")]
        [Range(0f, 20f)]
        [SerializeField] float minElevation = 0.6f;

        [Tooltip("Highest skyline, in degrees above this object's height.")]
        [Range(0f, 30f)]
        [SerializeField] float maxElevation = 2.5f;

        [Tooltip("Roughly how many hills fill the full circle.")]
        [Range(1f, 200f)]
        [SerializeField] float hillsAround = 18f;

        [Tooltip("Layers of finer bumps on top of the hills, each at twice the frequency and half the height of the one before.")]
        [Range(1, 8)]
        [SerializeField] int octaves = 4;

        [SerializeField] int seed = 1;

        [Tooltip("Metres the ring reaches below this object. It has to catch every ray that looks down past the terrain edge, or a band of the sky's ground colour shows between the terrain and the hills.")]
        [Min(0f)]
        [SerializeField] float skirtDepth = 500f;

        Mesh mesh;
        bool dirty = true;

        void Reset()
        {
            // past the shadow distance and outside any probe volume, so shadows and probes have nothing to give it
            var meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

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
                mesh = new Mesh { name = "Saga Horizon Ring", hideFlags = HideFlags.DontSave };
            }

            // a seeded offset into the noise field; kept large and positive so every seed reads a different, unmirrored stretch
            var random = new System.Random(seed);
            var noiseOffset = new Vector2(1000f + (float)random.NextDouble() * 9000f, 1000f + (float)random.NextDouble() * 9000f);
            // Perlin noise has about one feature per unit, and a circle of radius r is 2πr long, so this radius gives hillsAround features
            float noiseCircleRadius = hillsAround / (2f * Mathf.PI);

            var positions = new Vector3[segments * 2];
            var normals = new Vector3[segments * 2];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * 2f * Mathf.PI / segments;
                float cosine = Mathf.Cos(angle);
                float sine = Mathf.Sin(angle);

                float elevation = Mathf.Lerp(minElevation, maxElevation, SkylineNoise(cosine, sine, noiseCircleRadius, noiseOffset));
                // authored as an angle, so changing the radius keeps the hills the same size on screen
                float height = radius * Mathf.Tan(elevation * Mathf.Deg2Rad);

                positions[i * 2] = new Vector3(cosine * radius, -skirtDepth, sine * radius);
                positions[i * 2 + 1] = new Vector3(cosine * radius, height, sine * radius);

                // facing the centre and tilted up 45 degrees, a stand-in for hillsides seen from far away, so the sun and sky light them instead of a vertical wall
                Vector3 normal = new Vector3(-cosine, 1f, -sine).normalized;
                normals[i * 2] = normal;
                normals[i * 2 + 1] = normal;
            }

            var indices = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                // the column at the next angle sits to the left of the viewer looking out from the centre; the last column wraps to the first
                int next = (i + 1) % segments;
                int bottom = i * 2;
                int top = i * 2 + 1;
                int nextBottom = next * 2;
                int nextTop = next * 2 + 1;
                // clockwise seen from the centre, Unity's front face
                indices[i * 6 + 0] = nextTop;
                indices[i * 6 + 1] = top;
                indices[i * 6 + 2] = bottom;
                indices[i * 6 + 3] = nextTop;
                indices[i * 6 + 4] = bottom;
                indices[i * 6 + 5] = nextBottom;
            }

            mesh.Clear();
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.triangles = indices;
            mesh.RecalculateBounds();

            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        // fBm read along a circle in noise space, so angle 0 and 2π are the same sample and the ring closes without a seam; returns 0 to 1
        float SkylineNoise(float cosine, float sine, float noiseCircleRadius, Vector2 noiseOffset)
        {
            float noiseX = cosine * noiseCircleRadius + noiseOffset.x;
            float noiseY = sine * noiseCircleRadius + noiseOffset.y;
            float sum = 0f;
            float amplitude = 1f;
            float frequency = 1f;
            float amplitudeTotal = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amplitude * Mathf.PerlinNoise(noiseX * frequency, noiseY * frequency);
                amplitudeTotal += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }
            // PerlinNoise can overshoot 0 to 1 slightly
            return Mathf.Clamp01(sum / amplitudeTotal);
        }
    }
}
