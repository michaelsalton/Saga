using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // registers in edit mode too, so InteractionBeacons can draw beams in the scene view; it has no Update, so nothing else runs
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class InteractionMarker : MonoBehaviour
    {
        public enum MarkerStyle { Dot, Beacon }

        static readonly List<InteractionMarker> active = new();

        [SerializeField] MarkerStyle style = MarkerStyle.Dot;
        public MarkerStyle Style => style;
        public static IReadOnlyList<InteractionMarker> Active => active;

        // the occlusion test lets a ray stop on this object's own colliders
        public IInteractable Interactable { get; private set; }

        Collider[] colliders;

        // world-space box around every live collider, rebuilt per call so a swinging door stays covered
        public Bounds Bounds
        {
            get
            {
                // in edit mode colliders get added and removed after Awake, so the cached list can't be trusted
                if (!Application.isPlaying) CacheParts();
                Bounds combined = default;
                bool any = false;
                foreach (var part in colliders)
                {
                    // a disabled collider reports an empty box at the world origin, which would stretch the result
                    if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                    if (any) combined.Encapsulate(part.bounds);
                    else combined = part.bounds;
                    any = true;
                }
                return any ? combined : new Bounds(transform.position, Vector3.zero);
            }
        }

        void Awake() => CacheParts();

        void CacheParts()
        {
            Interactable = GetComponentInParent<IInteractable>();
            colliders = GetComponentsInChildren<Collider>(includeInactive: true);
        }

        // removal here keeps the static list clean when domain reload is off between play sessions
        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);
    }
}
