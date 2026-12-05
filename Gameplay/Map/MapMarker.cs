using System;
using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // a point of interest on the game menu's map, drawn at this object's position
    [DisallowMultipleComponent]
    public class MapMarker : MonoBehaviour
    {
        public enum RevealMode
        {
            // on the map from the start
            Always,
            // hidden until the player comes within Reveal Radius, or something calls Reveal
            WhenNear,
            // hidden until something calls Reveal, e.g. an interaction's UnityEvent
            Manual,
        }

        // every enabled marker in the loaded scenes, in the order they woke; the map tab reads this each time it opens
        static readonly List<MapMarker> active = new();
        public static IReadOnlyList<MapMarker> Active => active;

        // shared by every marker so a scene without a player searches once a second, not once per marker per frame
        static PlayerMotor player;
        static float nextPlayerSearch;
        const float PlayerSearchInterval = 1f;

        [Tooltip("Name in the game menu's location list and under the selected icon on the map, and in the toast when it's revealed.")]
        [SerializeField] string label;
        [Tooltip("A line under the name in the game menu's location details, e.g. the area it's in. Optional.")]
        [SerializeField] string subtitle;
        [Tooltip("Shown beside the map when the player picks this location from the list. Rich text tags like <b> work. Optional.")]
        [TextArea(3, 10)]
        [SerializeField] string description;
        [Tooltip("Drawn white on transparent. Empty uses the default map marker.")]
        [SerializeField] Texture2D icon;
        [SerializeField] RevealMode reveal = RevealMode.WhenNear;
        [Tooltip("How close the player has to come, in metres, for a When Near marker to appear.")]
        [SerializeField, Min(0f)] float revealRadius = 15f;
        [Tooltip("Show a \"Map updated\" toast when this marker is revealed.")]
        [SerializeField] bool notify = true;
        // how a save remembers this marker was found; filled in automatically, and changed only if it clashes with another marker
        [Tooltip("Identifies this marker in save files. Filled in automatically; changing it forgets that saved games found it.")]
        [SerializeField] string id;

        public string Id => id;
        public string Label => label;
        public string Subtitle => subtitle;
        public string Description => description;
        public Texture2D Icon => icon;
        public bool IsRevealed => reveal == RevealMode.Always || Map.IsDiscovered(id);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active.Clear();
            player = null;
            nextPlayerSearch = 0f;
        }

        void OnEnable() => active.Add(this);

        void OnDisable() => active.Remove(this);

        public void Reveal()
        {
            if (notify) Map.DiscoverAndNotify(id, label, icon);
            else Map.Discover(id);
        }

        void Update()
        {
            if (reveal != RevealMode.WhenNear || Map.IsDiscovered(id)) return;
            var target = FindPlayer();
            if (target == null) return;
            if ((target.transform.position - transform.position).sqrMagnitude <= revealRadius * revealRadius) Reveal();
        }

        static PlayerMotor FindPlayer()
        {
            if (player != null || Time.unscaledTime < nextPlayerSearch) return player;
            nextPlayerSearch = Time.unscaledTime + PlayerSearchInterval;
            player = FindAnyObjectByType<PlayerMotor>();
            return player;
        }

#if UNITY_EDITOR
        void Reset() => id = NewId();

        // a duplicated marker arrives with its original's id, and would then be found whenever the original is
        void OnValidate()
        {
            if (Application.isPlaying || !gameObject.scene.IsValid()) return;
            // OnValidate also runs while the scene is still loading, when its objects can't be listed yet; a duplicate is caught on the next edit
            if (!string.IsNullOrEmpty(id) && (!gameObject.scene.isLoaded || !SharesIdInScene())) return;
            id = NewId();
            UnityEditor.EditorUtility.SetDirty(this);
        }

        bool SharesIdInScene()
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                foreach (var other in root.GetComponentsInChildren<MapMarker>(true))
                {
                    if (other != this && other.id == id) return true;
                }
            }
            return false;
        }
#endif

        static string NewId() => Guid.NewGuid().ToString("N");

        void OnDrawGizmosSelected()
        {
            if (reveal != RevealMode.WhenNear) return;
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, revealRadius);
        }
    }
}
