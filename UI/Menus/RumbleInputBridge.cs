using Saga.Gameplay;
using UnityEngine;

namespace Saga.UI
{
    // here because this is the one assembly that sees both the UI (device tracking, menu cues) and the rumble (Gameplay); static, so no scene needs a component for it
    static class RumbleInputBridge
    {
        // after SubsystemRegistration, which clears the events this subscribes to
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Subscribe()
        {
            ActiveInput.Changed += OnInputChanged;
            OnInputChanged();
            UICueEvent.Sent += OnCue;
        }

        static void OnInputChanged() => Rumble.GamepadInUse = ActiveInput.Current == InputKind.Gamepad;

        // a felt tick on a gamepad, mostly on the light motor so it reads as a click rather than a shake; the rumble host
        // keeps it off for keyboard and mouse players and when Vibration is off in the settings
        static void OnCue(UICue cue)
        {
            switch (cue)
            {
                case UICue.Submit:
                    Rumble.InterfacePulse(0f, 0.25f, 0.04f);
                    break;
                case UICue.TabSwitch:
                    Rumble.InterfacePulse(0f, 0.18f, 0.03f);
                    break;
                // a press that did nothing, e.g. a slider already at its end: heavier and longer, so it reads as a bump
                case UICue.Denied:
                    Rumble.InterfacePulse(0.3f, 0.1f, 0.08f);
                    break;
            }
        }
    }
}
