using System;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Saga.Audio
{
    public static class SagaAudio
    {
        // the project's own config under any Resources/Saga folder wins; the package's default is the fallback, under a different path so Resources.Load never has two to pick between
        const string ConfigResourcePath = "Saga/AudioConfig";
        const string DefaultConfigResourcePath = "SagaDefaults/AudioConfig";
        // the mixer's floor; log10 of zero is minus infinity, so silence has to be clamped to something
        const float SilentDecibels = -80f;
        // below this the decibel value is already under the floor
        const float SilentLinear = 0.0001f;

        static readonly float[] volumes = new float[Enum.GetValues(typeof(AudioBus)).Length];
        static AudioConfig config;
        static bool configLoaded;
        static bool ready;

        // with domain reload off, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Array.Fill(volumes, 1f);
            config = null;
            configLoaded = false;
            ready = false;
            // engine state, not a static: a session that ended while paused would otherwise start the next one silent
            AudioListener.pause = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SpawnHost()
        {
            var host = new GameObject("SagaAudio");
            host.AddComponent<SagaAudioHost>();
            host.AddComponent<MusicDeck>();
            Object.DontDestroyOnLoad(host);
        }

        // loaded on first use: GameSettings pushes volumes from its own BeforeSceneLoad, and the order between the two isn't fixed
        static AudioConfig Config
        {
            get
            {
                if (configLoaded) return config;
                config = Resources.Load<AudioConfig>(ConfigResourcePath) ?? Resources.Load<AudioConfig>(DefaultConfigResourcePath);
                configLoaded = true;
                return config;
            }
        }

        // null without a config, which sends a source straight to the listener
        public static AudioMixerGroup Group(AudioBus bus) => Config != null ? Config.Find(bus).group : null;

        public static float GetVolume(AudioBus bus) => volumes[(int)bus];

        // linear 0..1, the way a slider reports it
        public static void SetVolume(AudioBus bus, float linear)
        {
            volumes[(int)bus] = Mathf.Clamp01(linear);
            // before the first frame the mixer's start snapshot would overwrite it; the host applies everything once that's past
            if (ready) Apply(bus);
        }

        // timeScale never reaches the audio thread, so a paused game keeps playing unless the listener is paused too
        // sources with ignoreListenerPause (menus, music) keep playing through it
        public static void SetPaused(bool paused) => AudioListener.pause = paused;

        // hearing is logarithmic, so equal slider steps have to be equal ratios of amplitude; 20 because dB is defined on power, which goes as amplitude squared
        public static float ToDecibels(float linear) => linear > SilentLinear ? 20f * Mathf.Log10(linear) : SilentDecibels;

        internal static void OnFirstFrame()
        {
            ready = true;
            if (Config == null) Debug.LogWarning($"No Resources/{ConfigResourcePath} or Resources/{DefaultConfigResourcePath} asset; only master volume applies, through the listener.");
            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                // checked once here instead of on every slider tick, which would repeat the warning per drag
                if (!Apply(bus)) Debug.LogWarning($"Audio mixer has no exposed parameter '{Config.Find(bus).volumeParameter}' for the {bus} bus.");
            }
        }

        static bool Apply(AudioBus bus)
        {
            var settings = Config;
            if (settings == null || settings.mixer == null)
            {
                // without a mixer the listener's linear gain is the only control left, and only master can use it
                if (bus == AudioBus.Master) AudioListener.volume = volumes[(int)bus];
                return true;
            }
            string parameter = settings.Find(bus).volumeParameter;
            // a bus left unnamed in the config is opted out, not misconfigured
            if (string.IsNullOrEmpty(parameter)) return true;
            return settings.mixer.SetFloat(parameter, ToDecibels(volumes[(int)bus]));
        }
    }
}
