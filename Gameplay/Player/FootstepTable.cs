using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Saga.Gameplay
{
    // keyed on Material so terrain and meshes share one table: a terrain layer is found by its Standard layer material
    [CreateAssetMenu(menuName = "Saga/Footstep Table", fileName = "FootstepTable")]
    public class FootstepTable : ScriptableObject
    {
        [Serializable]
        public class Surface
        {
            // only labels the entry in the inspector list
            public string name;
            public Material[] materials = Array.Empty<Material>();
            // an Audio Random Container set to Manual trigger varies clip and pitch, so a walk doesn't repeat one sample
            public AudioResource step;
            // left empty, landings on this surface use the step sound
            public AudioResource land;
            [Range(0f, 1f)] public float volume = 1f;
        }

        // anything underfoot that no entry lists, including no hit at all
        [SerializeField] Surface fallback = new() { name = "Fallback" };
        [SerializeField] Surface[] surfaces = Array.Empty<Surface>();

        Dictionary<Material, Surface> lookup;

        // inspector edits during Play would otherwise keep answering from the old lookup
        void OnValidate() => lookup = null;

        public Surface Find(Material material)
        {
            if (lookup == null) BuildLookup();
            return material != null && lookup.TryGetValue(material, out var surface) ? surface : fallback;
        }

        void BuildLookup()
        {
            lookup = new Dictionary<Material, Surface>();
            foreach (var surface in surfaces)
            {
                foreach (var material in surface.materials)
                {
                    // a material listed twice keeps its first surface, the same answer every time
                    if (material != null) lookup.TryAdd(material, surface);
                }
            }
        }
    }
}
