using UnityEngine;
using UnityEngine.InputSystem;

namespace Saga.Gameplay
{
    // a MonoBehaviour only for the frame tick and the focus and shutdown callbacks; the state lives in Rumble
    [DisallowMultipleComponent]
    class RumbleHost : MonoBehaviour
    {
        // each SetMotorSpeeds sends a report to the pad; resending the same speeds every frame is wasted traffic
        const float ChangeThreshold = 0.01f;

        Gamepad driven;
        float sentLow;
        float sentHigh;

        void Update()
        {
            // game effects are frozen, not cleared, while a menu or loading cover holds the game: the shake resumes with the sound it belongs to.
            // menu pulses run on real time regardless, since menus are open exactly while the game is suspended
            bool suspended = GameTime.IsSuspended;
            float deltaTime = Time.unscaledDeltaTime;
            Rumble.Step(suspended ? 0f : deltaTime, deltaTime, gameAllowed: !suspended, out float low, out float high);

            bool allowed = GameSettings.Current.Vibration && Rumble.GamepadInUse;
            if (!allowed) low = high = 0f;

            // the pad the player last used; a pad that stopped being current is silenced before the new one starts
            var gamepad = Gamepad.current;
            if (gamepad != driven) Silence();
            driven = gamepad;
            if (driven == null) return;
            if (Mathf.Abs(low - sentLow) < ChangeThreshold && Mathf.Abs(high - sentHigh) < ChangeThreshold) return;
            driven.SetMotorSpeeds(low, high);
            sentLow = low;
            sentHigh = high;
        }

        // with Run In Background off the player loop stops right after this, and a running motor would keep going while the game is out of focus
        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) Silence();
        }

        // leaving Play mode or quitting; without this the pad keeps buzzing in the editor after Play ends
        void OnDisable() => Silence();

        void Silence()
        {
            // ResetHaptics, not SetMotorSpeeds(0, 0): it also clears anything a platform layer queued
            if (driven != null && driven.added) driven.ResetHaptics();
            sentLow = 0f;
            sentHigh = 0f;
        }
    }
}
