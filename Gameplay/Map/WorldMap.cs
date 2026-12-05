using UnityEngine;

namespace Saga.Gameplay
{
    // the game menu's map: one painted image for the whole game, and the stretch of world (X and Z) it covers
    [CreateAssetMenu(menuName = "Saga/World Map")]
    public class WorldMap : ScriptableObject
    {
        [Tooltip("The map picture. North (+Z) is the top of the image.")]
        [SerializeField] Texture2D image;
        [Tooltip("World X and Z at the image's bottom-left corner.")]
        [SerializeField] Vector2 worldMin = new(-500f, -500f);
        [Tooltip("World X and Z at the image's top-right corner.")]
        [SerializeField] Vector2 worldMax = new(500f, 500f);
        [Tooltip("How far the player can zoom in, as a multiple of the view that shows the whole map.")]
        [SerializeField, Min(1f)] float maxZoom = 4f;
        [Tooltip("How far in the map opens, and the closest picking a location zooms to, as a multiple of the view that shows the whole map. Above 1 so there's room to pan.")]
        [SerializeField, Min(1f)] float startZoom = 2f;

        public Texture2D Image => image;
        public float MaxZoom => maxZoom;
        // never past MaxZoom, which the player's own zooming is held to as well
        public float StartZoom => Mathf.Clamp(startZoom, 1f, Mathf.Max(1f, maxZoom));

        // 0..1 across the image, (0, 0) bottom-left; outside that range lies off the map
        public Vector2 ToMap(Vector3 world)
        {
            var size = worldMax - worldMin;
            return new Vector2((world.x - worldMin.x) / size.x, (world.z - worldMin.y) / size.y);
        }

        public static bool IsOnMap(Vector2 mapPoint) => mapPoint.x >= 0f && mapPoint.x <= 1f && mapPoint.y >= 0f && mapPoint.y <= 1f;

        // a zero-size area would divide by zero in ToMap
        void OnValidate()
        {
            worldMax.x = Mathf.Max(worldMax.x, worldMin.x + 1f);
            worldMax.y = Mathf.Max(worldMax.y, worldMin.y + 1f);
        }
    }
}
