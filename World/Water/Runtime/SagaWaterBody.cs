using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // a water surface the underwater pass can find: its height, its footprint, and the material whose absorption and scatter colour the camera sees from inside
    // no RequireComponent: Renderer is abstract, so Unity couldn't add one for you anyway; without a renderer the body is skipped
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Water Body")]
    [DisallowMultipleComponent]
    public class SagaWaterBody : MonoBehaviour
    {
        static readonly List<SagaWaterBody> active = new List<SagaWaterBody>();

        Renderer surfaceRenderer;

        // the transform's Y: a SagaWaterGrid keeps only that from the transform, and a flat pond mesh sits at local Y = 0
        public float SurfaceHeight => transform.position.y;
        public Material SurfaceMaterial => surfaceRenderer != null ? surfaceRenderer.sharedMaterial : null;

        void OnEnable()
        {
            surfaceRenderer = GetComponent<Renderer>();
            active.Add(this);
        }

        void OnDisable()
        {
            active.Remove(this);
        }

        // the renderer's world bounds in XZ; a SagaWaterGrid's are a million metres wide, so the ocean covers everywhere
        bool Covers(Vector3 position)
        {
            Bounds bounds = surfaceRenderer.bounds;
            return position.x >= bounds.min.x && position.x <= bounds.max.x && position.z >= bounds.min.z && position.z <= bounds.max.z;
        }

        // the closest point on any water surface: inside a footprint that's straight above or below, outside it's the nearest edge at surface height
        public static SagaWaterBody Nearest(Vector3 position, out Vector3 closestPoint)
        {
            SagaWaterBody nearest = null;
            closestPoint = position;
            float bestDistance = float.MaxValue;
            foreach (SagaWaterBody body in active)
            {
                if (body.surfaceRenderer == null) continue;
                Bounds bounds = body.surfaceRenderer.bounds;
                var point = new Vector3(
                    Mathf.Clamp(position.x, bounds.min.x, bounds.max.x),
                    body.SurfaceHeight,
                    Mathf.Clamp(position.z, bounds.min.z, bounds.max.z));
                float distance = (point - position).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                nearest = body;
                closestPoint = point;
            }
            return nearest;
        }

        // the highest surface whose footprint holds this point; the ocean sheet runs under every pond, and the higher one is the one drawn
        public static SagaWaterBody Above(Vector3 position)
        {
            SagaWaterBody highest = null;
            foreach (SagaWaterBody body in active)
            {
                if (body.surfaceRenderer == null || !body.Covers(position))
                    continue;
                if (highest == null || body.SurfaceHeight > highest.SurfaceHeight)
                    highest = body;
            }
            return highest;
        }
    }
}
