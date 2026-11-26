using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Saga.UI
{
    [CreateAssetMenu(menuName = "Saga/UI/Sound Bank", fileName = "UISoundBank")]
    public class UISoundBank : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public UICue cue;
            // a plain AudioClip, or an Audio Random Container set to Manual trigger for pitch and clip variation
            public AudioResource sound;
            [Range(0f, 1f)] public float volume = 1f;
            // repeats closer together than this are dropped, so a dragged slider ticks instead of buzzing
            [Min(0f)] public float minimumInterval = 0.05f;
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();

        // null when the bank has nothing for this cue, which plays silence
        public Entry Find(UICue cue)
        {
            foreach (var entry in entries)
            {
                if (entry.cue == cue && entry.sound != null) return entry;
            }
            return null;
        }
    }
}
