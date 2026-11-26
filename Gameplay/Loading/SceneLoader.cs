using System;
using Saga.Rendering;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Saga.Gameplay
{
    public static class SceneLoader
    {
        // first draws of a new scene compile shader variants and upload textures; these frames hide that stutter
        const int SettleFrames = 3;
        // a fast load would flash the tip too briefly to read
        const float MinimumVisibleSeconds = 1.5f;

        static SceneCover cover;

        public static bool IsLoading { get; private set; }
        // read by the new scene's Start, which runs after activation and before the cover lifts
        public static bool IsCovered { get; private set; }
        public static event Action Uncovering;

        // with domain reload off, statics survive from the last play session
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            cover = null;
            IsLoading = false;
            IsCovered = false;
            // subscribers from the last session are destroyed objects
            Uncovering = null;
        }

        // Gameplay can't see the UI type that draws the cover, so that code spawns itself and registers here
        public static void SetCover(SceneCover sceneCover) => cover = sceneCover;

        // async void: callers are button handlers that don't wait, and Unity logs what an async void throws
        public static async void Load(string sceneName, Action onCovered = null, bool waitForContinue = false)
        {
            // a second submit during the fade would start a load this cover isn't tracking
            if (IsLoading) return;
            IsLoading = true;
            // a static has no destroyCancellationToken; this one cancels when Play mode exits
            var cancel = Application.exitCancellationToken;
            try
            {
                if (cover != null) await cover.ShowAsync();
                IsCovered = true;
                onCovered?.Invoke();
                float coveredAt = Time.unscaledTime;

                var operation = SceneManager.LoadSceneAsync(sceneName);
                // null when the scene isn't in the build list; Unity has already logged why
                if (operation == null)
                {
                    Uncover();
                    if (cover != null) await cover.HideAsync();
                    return;
                }
                await operation;

                for (int i = 0; i < SettleFrames; i++) await Awaitable.NextFrameAsync(cancel);
                // the warmup started at launch and usually finished under the main menu; if not, the rest compiles here, out of sight, instead of during play
                while (!ShaderWarmup.IsComplete) await Awaitable.NextFrameAsync(cancel);
                while (Time.unscaledTime - coveredAt < MinimumVisibleSeconds) await Awaitable.NextFrameAsync(cancel);
                if (waitForContinue && cover != null) await cover.WaitForContinueAsync();
                // control comes back at the press, not after the fade, so the fade-out doesn't feel like dead input
                Uncover();
                if (cover != null) await cover.HideAsync();
            }
            // leaving Play mode mid-load is expected, not an error
            catch (OperationCanceledException) { }
            finally
            {
                // a failed load must not leave the next scene frozen
                if (IsCovered) Uncover();
                IsLoading = false;
            }
        }

        static void Uncover()
        {
            IsCovered = false;
            Uncovering?.Invoke();
        }
    }
}
