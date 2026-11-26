using UnityEngine;

namespace Saga.Gameplay
{
    // one owner for the gameplay time scale, so a pause restores what gameplay asked for instead of a snapshot taken when it began
    public static class GameTime
    {
        static float scale = 1f;

        public static bool IsSuspended { get; private set; }

        // with domain reload off, a slow-motion value from the last session would carry into this one
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            scale = 1f;
            IsSuspended = false;
        }

        // set while suspended, it waits for Resume; writing Time.timeScale directly would unfreeze the paused game
        public static float Scale
        {
            get => scale;
            set
            {
                scale = Mathf.Max(0f, value);
                if (!IsSuspended) Time.timeScale = scale;
            }
        }

        public static void Suspend()
        {
            IsSuspended = true;
            Time.timeScale = 0f;
        }

        public static void Resume()
        {
            IsSuspended = false;
            Time.timeScale = scale;
        }
    }
}
