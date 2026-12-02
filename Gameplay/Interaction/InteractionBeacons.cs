using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Gameplay
{
    // draws the world-space light beam for markers set to the Beacon style; dots stay on the HUD
    [DisallowMultipleComponent]
    public class InteractionBeacons : MonoBehaviour
    {
        static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        static readonly int WidthId = Shader.PropertyToID("_Width");
        static readonly int HeightId = Shader.PropertyToID("_Height");
        static readonly int SinkId = Shader.PropertyToID("_Sink");

        // how far below the object to look for ground before falling back to the object's own base
        const float GroundSearchDepth = 5f;
        // a raycast ignores colliders it starts inside, so starting just above the object's base keeps it from stopping on the object
        const float GroundSearchLift = 0.1f;

        // a Saga/Interaction Beacon material; every beam shares it, so edits to it show live in play mode
        [SerializeField] Material beamMaterial;
        [SerializeField] Interactor interactor;
        // measured from the eye to the nearest part of the object's colliders
        [Range(1f, 50f)]
        [SerializeField] float showDistance = 20f;
        // metres inside showDistance over which the beam fades in, so it doesn't pop at the threshold
        [Range(0.1f, 5f)]
        [SerializeField] float fadeBand = 1f;
        // set to the Ground layer to stand beams on the terrain instead of on the table an object sits on
        [SerializeField] LayerMask groundLayers = ~0;
        [Range(0f, 1f)]
        [SerializeField] float collectedVisibility = 0.3f;

        readonly List<MeshRenderer> beams = new();
        MaterialPropertyBlock properties;
        Mesh beamMesh;
        Transform container;

        void Awake()
        {
            // a prefab can't hold a reference to the scene's player, so an empty field finds it instead
            if (interactor == null) interactor = FindAnyObjectByType<Interactor>();
            if (interactor == null || beamMaterial == null)
            {
                Debug.LogWarning("[InteractionBeacons] Needs an Interactor in the scene and a beam material; beacons are off.", this);
                enabled = false;
                return;
            }
            properties = new MaterialPropertyBlock();
            beamMesh = BuildBeamMesh();
            // a root of its own: parented under the player, the beams would ride along with it
            container = new GameObject("Interaction Beacons").transform;
        }

        void OnDestroy()
        {
            if (container != null) Destroy(container.gameObject);
            if (beamMesh != null) Destroy(beamMesh);
        }

        void OnDisable() => HideFrom(0);

        // after every Update, so markers on moving objects are read where they ended up this frame
        void LateUpdate()
        {
            Transform view = interactor.View;
            if (view == null || !interactor.isActiveAndEnabled)
            {
                HideFrom(0);
                return;
            }

            int shown = 0;
            foreach (var marker in InteractionMarker.Active)
            {
                if (marker.Style != InteractionMarker.MarkerStyle.Beacon) continue;
                Bounds bounds = marker.Bounds;
                // nearest part of the object, matching how Interactor measures reach
                float distance = Vector3.Distance(view.position, bounds.ClosestPoint(view.position));
                if (distance > showDistance) continue;

                float visibility = Mathf.Clamp01((showDistance - distance) / fadeBand);
                if (marker.Interactable is ICollectible collectible && collectible.IsCollected) visibility *= collectedVisibility;

                MeshRenderer beam = GetBeam(shown++);
                beam.transform.position = GroundPoint(bounds);
                // a property block keeps one shared material, at the cost of the SRP Batcher for these few renderers
                properties.SetFloat(VisibilityId, visibility);
                beam.SetPropertyBlock(properties);
            }
            HideFrom(shown);
        }

        Vector3 GroundPoint(Bounds bounds)
        {
            Vector3 origin = new(bounds.center.x, bounds.min.y + GroundSearchLift, bounds.center.z);
            // triggers skipped: an oversized hit volume isn't something to stand on
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, GroundSearchDepth, groundLayers, QueryTriggerInteraction.Ignore)) return hit.point;
            return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        // the vertex shader rebuilds the quad around the pivot from uv, so the positions here never reach the screen
        Mesh BuildBeamMesh()
        {
            float width = beamMaterial.GetFloat(WidthId);
            float height = beamMaterial.GetFloat(HeightId);
            float sink = beamMaterial.GetFloat(SinkId);
            var mesh = new Mesh { name = "Interaction Beam" };
            mesh.vertices = new Vector3[4];
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            // culling uses these bounds, not where the shader puts the vertices; turning to face the camera sweeps a width-wide square
            mesh.bounds = new Bounds(new Vector3(0f, (height - sink) * 0.5f, 0f), new Vector3(width, height + sink, width));
            return mesh;
        }

        MeshRenderer GetBeam(int index)
        {
            if (index == beams.Count)
            {
                var beamObject = new GameObject("Beam");
                beamObject.transform.SetParent(container, false);
                beamObject.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                var created = beamObject.AddComponent<MeshRenderer>();
                created.sharedMaterial = beamMaterial;
                created.shadowCastingMode = ShadowCastingMode.Off;
                created.receiveShadows = false;
                created.lightProbeUsage = LightProbeUsage.Off;
                created.reflectionProbeUsage = ReflectionProbeUsage.Off;
                beams.Add(created);
            }
            MeshRenderer beam = beams[index];
            beam.enabled = true;
            return beam;
        }

        void HideFrom(int index)
        {
            for (int i = index; i < beams.Count; i++) beams[i].enabled = false;
        }
    }
}
