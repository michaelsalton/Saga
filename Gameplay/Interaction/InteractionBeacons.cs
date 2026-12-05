using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Gameplay
{
    // draws the world-space light beam for markers set to the Beacon style; dots stay on the HUD
    // runs in edit mode too, showing every beacon so they can be placed and tuned without entering play mode
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class InteractionBeacons : MonoBehaviour
    {
        static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        static readonly int WidthId = Shader.PropertyToID("_Width");
        static readonly int HeightId = Shader.PropertyToID("_Height");
        static readonly int SeedId = Shader.PropertyToID("_Seed");

        // how far below the object to look for ground before falling back to the object's own base
        const float GroundSearchDepth = 5f;
        // a raycast ignores colliders it starts inside, so starting just above the object's base keeps it from stopping on the object
        const float GroundSearchLift = 0.1f;

        // a Saga/Interaction Beacon material; every beam shares it, so edits to it show live in play mode
        [SerializeField] Material beamMaterial;
        // the look once a collectible has been read or inspected; empty keeps beamMaterial for both
        [SerializeField] Material collectedMaterial;
        // seconds the beam takes to cross from one material to the other after collecting; 0 switches instantly
        [Range(0f, 3f)]
        [SerializeField] float collectedFade = 0.75f;
        // empty uses the main camera; the beams are scenery, so they follow whatever is looking, fly and debug cameras included
        [SerializeField] Camera viewCamera;
        // measured from the camera to the nearest part of the object's colliders
        [Range(1f, 50f)]
        [SerializeField] float showDistance = 20f;
        // metres inside showDistance over which the beam fades in, so it doesn't pop at the threshold
        [Range(0.1f, 5f)]
        [SerializeField] float fadeBand = 1f;
        // set to the Ground layer to stand beams on the terrain instead of on the table an object sits on
        [SerializeField] LayerMask groundLayers = ~0;

        readonly List<MeshRenderer> beams = new();
        // how far each marker is through its cross to the collected material, 0 to 1
        readonly Dictionary<InteractionMarker, float> collectedBlend = new();
        readonly List<InteractionMarker> staleMarkers = new();
        MaterialPropertyBlock properties;
        Mesh beamMesh;
        Transform container;

        // built on enable and torn down on disable, so edit mode's enable/disable around recompiles and play mode never leaks beams
        void OnEnable()
        {
            if (beamMaterial == null)
            {
                // not switched off: in edit mode that would be saved into the scene
                Debug.LogWarning("[InteractionBeacons] Needs a beam material; beacons are off.", this);
                return;
            }
            properties = new MaterialPropertyBlock();
            beamMesh = BuildBeamMesh();
            // a root of its own: parented under the player, the beams would ride along with it
            var root = new GameObject("Interaction Beacons")
            {
                // never written to the scene; hidden in edit mode so it doesn't clutter the hierarchy, visible in play mode for debugging
                hideFlags = Application.isPlaying ? HideFlags.DontSave : HideFlags.HideAndDontSave,
            };
            container = root.transform;
        }

        void OnDisable()
        {
            if (container != null) DestroyOwned(container.gameObject);
            if (beamMesh != null) DestroyOwned(beamMesh);
            container = null;
            beamMesh = null;
            beams.Clear();
            collectedBlend.Clear();
        }

        Material CollectedMaterial => collectedMaterial != null ? collectedMaterial : beamMaterial;

        static void DestroyOwned(UnityEngine.Object owned)
        {
            if (Application.isPlaying) Destroy(owned);
            else DestroyImmediate(owned);
        }

        // after every Update, so markers on moving objects are read where they ended up this frame
        void LateUpdate()
        {
            // no material, so nothing was built
            if (container == null) return;

            bool editing = !Application.isPlaying;
            // in edit mode every beacon shows at full strength: the scene view camera isn't Camera.main, so distance from it means nothing
            Transform view = null;
            if (!editing)
            {
                // looked up each frame when unassigned, since a scene load or camera swap can replace the main camera
                Camera viewer = viewCamera != null ? viewCamera : Camera.main;
                if (viewer == null)
                {
                    HideFrom(0);
                    return;
                }
                view = viewer.transform;
            }
            // nothing simulates physics in edit mode, so colliders dragged in the scene view haven't reached the ground raycast yet
            else Physics.SyncTransforms();

            ForgetDestroyedMarkers();

            int shown = 0;
            foreach (var marker in InteractionMarker.Active)
            {
                if (marker.Style != InteractionMarker.MarkerStyle.Beacon) continue;
                Bounds bounds = marker.Bounds;

                float visibility = 1f;
                if (!editing)
                {
                    // nearest part of the object, so a large object's beam doesn't wait until you reach its centre
                    float distance = Vector3.Distance(view.position, bounds.ClosestPoint(view.position));
                    if (distance > showDistance) continue;
                    visibility = Mathf.Clamp01((showDistance - distance) / fadeBand);
                }

                bool collected = marker.Interactable is ICollectible collectible && collectible.IsCollected;
                float blend = CollectedBlend(marker, collected, editing);
                Vector3 ground = GroundPoint(bounds);
                float seed = Seed(marker);
                // mid-fade both beams draw on the same spot; they add light, so the cross never dips or doubles much
                if (blend < 1f) ShowBeam(shown++, beamMaterial, ground, visibility * (1f - blend), seed);
                if (blend > 0f) ShowBeam(shown++, CollectedMaterial, ground, visibility * blend, seed);
            }
            HideFrom(shown);
        }

        float CollectedBlend(InteractionMarker marker, bool collected, bool instant)
        {
            float target = collected ? 1f : 0f;
            // a marker seen for the first time takes its state as it is, so one restored from a save doesn't replay its fade
            if (instant || collectedFade <= 0f || !collectedBlend.TryGetValue(marker, out float blend)) blend = target;
            else blend = Mathf.MoveTowards(blend, target, Time.deltaTime / collectedFade);
            collectedBlend[marker] = blend;
            return blend;
        }

        void ForgetDestroyedMarkers()
        {
            foreach (var marker in collectedBlend.Keys)
                if (marker == null) staleMarkers.Add(marker);
            foreach (var marker in staleMarkers) collectedBlend.Remove(marker);
            staleMarkers.Clear();
        }

        void ShowBeam(int index, Material material, Vector3 position, float visibility, float seed)
        {
            MeshRenderer beam = GetBeam(index);
            // pooled beams serve either state, so each takes the material it needs this frame
            if (beam.sharedMaterial != material) beam.sharedMaterial = material;
            beam.transform.position = position;
            // a property block keeps the materials shared, at the cost of the SRP Batcher for these few renderers
            properties.SetFloat(VisibilityId, visibility);
            // tied to the marker, not the pooled beam, so a beam's motion doesn't jump when the pool reshuffles
            properties.SetFloat(SeedId, seed);
            beam.SetPropertyBlock(properties);
        }

        // a stable 0..1 value per marker from its entity id
        static float Seed(InteractionMarker marker)
        {
            uint hash = unchecked((uint)marker.GetEntityId().GetHashCode() * 2654435761u);
            return (hash >> 8) / 16777216f;
        }

        Vector3 GroundPoint(Bounds bounds)
        {
            Vector3 origin = new(bounds.center.x, bounds.min.y + GroundSearchLift, bounds.center.z);
            // triggers skipped: an oversized hit volume isn't something to stand on
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, GroundSearchDepth, groundLayers, QueryTriggerInteraction.Ignore)) return hit.point;
            return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        // a unit box (x and z in -1..1, y in 0..1) the vertex shader sizes from the material; the fragment shader traces
        // the view ray against the beam's axis inside it, so the box only marks which pixels the beam can touch
        Mesh BuildBeamMesh()
        {
            // one mesh serves both materials, so its culling box has to hold the larger of the two
            float width = Mathf.Max(beamMaterial.GetFloat(WidthId), CollectedMaterial.GetFloat(WidthId));
            float height = Mathf.Max(beamMaterial.GetFloat(HeightId), CollectedMaterial.GetFloat(HeightId));
            var mesh = new Mesh { name = "Interaction Beam", hideFlags = HideFlags.DontSave };
            // corner i sits at x = bit 0, y = bit 1, z = bit 2
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++) corners[i] = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? 0f : 1f, (i & 4) == 0 ? -1f : 1f);
            mesh.vertices = corners;
            // clockwise seen from outside; the shader culls these and draws the inside faces
            mesh.triangles = new[]
            {
                0, 2, 3, 0, 3, 1, // -z
                5, 7, 6, 5, 6, 4, // +z
                4, 6, 2, 4, 2, 0, // -x
                1, 3, 7, 1, 7, 5, // +x
                2, 6, 7, 2, 7, 3, // +y
                1, 5, 4, 1, 4, 0, // -y
            };
            // culling uses these bounds, not where the shader puts the vertices; read once, so a larger Width or Height set in play mode can cull early
            mesh.bounds = new Bounds(new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, width));
            return mesh;
        }

        MeshRenderer GetBeam(int index)
        {
            if (index == beams.Count)
            {
                // flags aren't inherited from the root, and an edit-mode beam saved into the scene would outlive this component
                var beamObject = new GameObject("Beam") { hideFlags = container.gameObject.hideFlags };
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
