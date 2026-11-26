using Saga.Gameplay;
using UnityEngine;

namespace Saga.UI
{
    // here because this is the one assembly that sees both the capture (Gameplay) and the HUD (UI); static, so no scene needs a component for it
    static class ThumbnailHudBridge
    {
        // after SubsystemRegistration, which clears the event this subscribes to
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Subscribe() => SaveThumbnail.Capturing += OnCapturing;

        // a save's picture is the world; prompts, markers and toasts drawn over it would date it to one moment of UI
        static void OnCapturing(bool capturing)
        {
            foreach (var hud in HudLayer.Active) hud.HiddenForCapture = capturing;
        }
    }
}
