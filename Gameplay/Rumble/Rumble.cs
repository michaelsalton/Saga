using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Saga.Gameplay
{
    // the only code that sets motor speeds; a motor holds its last speed until told otherwise, so one owner is what guarantees it stops
    public static class Rumble
    {
        class Playing
        {
            public RumbleEffect Effect;
            public float Low;
            public float High;
            public float Duration;
            public float Elapsed;
            // menu feedback: plays while the game is suspended, which is exactly when menus are open
            public bool Interface;
        }

        static readonly List<Playing> playing = new();

        // set by the UI from the device the player last touched; a pad lying on the desk shouldn't buzz under a keyboard player
        public static bool GamepadInUse { get; set; }

        // with domain reload off, last session's effects would resume on the next Play
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            playing.Clear();
            GamepadInUse = false;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SpawnHost()
        {
            var host = new GameObject("Rumble");
            host.AddComponent<RumbleHost>();
            Object.DontDestroyOnLoad(host);
        }

        public static void Play(RumbleEffect effect)
        {
            if (effect == null) return;
            playing.Add(new Playing { Effect = effect, Duration = effect.Duration });
        }

        // a flat pulse at fixed speeds, for one-offs that don't deserve an asset; speeds are 0..1
        public static void Pulse(float low, float high, float seconds)
        {
            if (seconds <= 0f) return;
            playing.Add(new Playing { Low = Mathf.Clamp01(low), High = Mathf.Clamp01(high), Duration = seconds });
        }

        // a flat pulse for menu feedback, e.g. a confirm or a refused press; unlike Pulse it plays while menus have the game suspended
        public static void InterfacePulse(float low, float high, float seconds)
        {
            if (seconds <= 0f) return;
            playing.Add(new Playing { Low = Mathf.Clamp01(low), High = Mathf.Clamp01(high), Duration = seconds, Interface = true });
        }

        public static void Stop(RumbleEffect effect) => playing.RemoveAll(entry => entry.Effect == effect);

        public static void StopAll() => playing.Clear();

        // an effect started in the old scene belongs to something that no longer exists
        static void OnSceneUnloaded(Scene _) => StopAll();

        // advances every effect and returns the speed each motor should run at now; game effects advance by gameDeltaTime and only count when
        // gameAllowed, menu pulses advance by interfaceDeltaTime and always count
        internal static void Step(float gameDeltaTime, float interfaceDeltaTime, bool gameAllowed, out float low, out float high)
        {
            low = 0f;
            high = 0f;
            // backwards, so removing a finished effect doesn't skip the one after it
            for (int i = playing.Count - 1; i >= 0; i--)
            {
                var entry = playing[i];
                entry.Elapsed += entry.Interface ? interfaceDeltaTime : gameDeltaTime;
                if (entry.Elapsed >= entry.Duration)
                {
                    playing.RemoveAt(i);
                    continue;
                }
                // a game effect held while a menu is open keeps its place and stays silent
                if (!entry.Interface && !gameAllowed) continue;
                float normalizedTime = entry.Elapsed / entry.Duration;
                // the strongest effect wins per motor; adding them would pin both motors at full whenever two overlap
                low = Mathf.Max(low, entry.Effect != null ? entry.Effect.LowAt(normalizedTime) : entry.Low);
                high = Mathf.Max(high, entry.Effect != null ? entry.Effect.HighAt(normalizedTime) : entry.High);
            }
        }
    }
}
