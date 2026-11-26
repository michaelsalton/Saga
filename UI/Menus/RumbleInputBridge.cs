using Saga.Gameplay;
using UnityEngine;

namespace Saga.UI
{
    // here because this is the one assembly that sees both the device tracking (UI) and the rumble (Gameplay); static, so no scene needs a component for it
    static class RumbleInputBridge
    {
        // after SubsystemRegistration, which clears the event this subscribes to
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Subscribe()
        {
            ActiveInput.Changed += OnInputChanged;
            OnInputChanged();
        }

        static void OnInputChanged() => Rumble.GamepadInUse = ActiveInput.Current == InputKind.Gamepad;
    }
}
