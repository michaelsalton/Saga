using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Saga.Audio
{
    // code that runs before any scene has no inspector, so the mixer reference comes from this asset in a Resources folder
    [CreateAssetMenu(menuName = "Saga/Audio Config", fileName = "AudioConfig")]
    public class AudioConfig : ScriptableObject
    {
        [Serializable]
        public class Bus
        {
            public AudioMixerGroup group;
            // the name in the mixer's Exposed Parameters list; the group's Volume has to be exposed under it
            public string volumeParameter;
        }

        public AudioMixer mixer;
        public Bus master = new() { volumeParameter = "MasterVolume" };
        public Bus music = new() { volumeParameter = "MusicVolume" };
        public Bus sfx = new() { volumeParameter = "SfxVolume" };
        public Bus voice = new() { volumeParameter = "VoiceVolume" };
        public Bus ui = new() { volumeParameter = "UiVolume" };

        public Bus Find(AudioBus bus) => bus switch
        {
            AudioBus.Music => music,
            AudioBus.Sfx => sfx,
            AudioBus.Voice => voice,
            AudioBus.Ui => ui,
            _ => master,
        };
    }
}
