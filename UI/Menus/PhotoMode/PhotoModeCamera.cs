using UnityEngine;
using UnityEngine.InputSystem;

namespace Saga.UI
{
    // flies photo mode's camera on unscaled time while the game is paused; mouse and keyboard or a gamepad, read straight from the devices
    [DisallowMultipleComponent]
    public class PhotoModeCamera : MonoBehaviour
    {
        const float MoveSpeed = 3f;
        const float BoostMultiplier = 3f;
        // degrees per pixel of mouse movement, and per second at full stick
        const float MouseLookSensitivity = 0.1f;
        const float StickLookSpeed = 120f;
        const float StickDeadZone = 0.15f;

        // how far from where photo mode opened the camera may go, so it can't fly out of the level or under the ground for long
        public float MaxDistance = 12f;
        // false while the panel is up: the sticks and keys belong to the menu then
        public bool Controllable;
        public float Roll;

        Vector3 origin;
        float yaw;
        float pitch;

        public void Begin(Vector3 position, Quaternion rotation)
        {
            origin = position;
            transform.SetPositionAndRotation(position, rotation);
            Vector3 euler = rotation.eulerAngles;
            yaw = euler.y;
            // eulerAngles reports 0..360; looking slightly up comes back as ~350
            pitch = Mathf.Clamp(euler.x > 180f ? euler.x - 360f : euler.x, -89f, 89f);
            Roll = 0f;
        }

        void OnDisable() => SetCursorLocked(false);

        void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;
            Vector2 look = Vector2.zero;
            Vector3 move = Vector3.zero;
            float boost = 1f;

            if (Controllable)
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    if (mouse.rightButton.wasPressedThisFrame) SetCursorLocked(true);
                    if (mouse.rightButton.wasReleasedThisFrame) SetCursorLocked(false);
                    // already pixels this frame, so no deltaTime
                    if (mouse.rightButton.isPressed) look += mouse.delta.ReadValue() * MouseLookSensitivity;
                }

                var keyboard = Keyboard.current;
                if (keyboard != null)
                {
                    if (keyboard.wKey.isPressed) move.z += 1f;
                    if (keyboard.sKey.isPressed) move.z -= 1f;
                    if (keyboard.dKey.isPressed) move.x += 1f;
                    if (keyboard.aKey.isPressed) move.x -= 1f;
                    if (keyboard.eKey.isPressed) move.y += 1f;
                    if (keyboard.qKey.isPressed) move.y -= 1f;
                    if (keyboard.leftShiftKey.isPressed) boost = BoostMultiplier;
                }

                var gamepad = Gamepad.current;
                if (gamepad != null)
                {
                    look += DeadZone(gamepad.rightStick.ReadValue()) * (StickLookSpeed * deltaTime);
                    Vector2 stick = DeadZone(gamepad.leftStick.ReadValue());
                    move.x += stick.x;
                    move.z += stick.y;
                    move.y += gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
                    if (gamepad.leftStickButton.isPressed) boost = BoostMultiplier;
                }
            }
            else SetCursorLocked(false);

            yaw += look.x;
            // screen and stick Y are up, but positive pitch tilts the camera down
            pitch = Mathf.Clamp(pitch - look.y, -89f, 89f);
            var heading = Quaternion.Euler(pitch, yaw, 0f);
            // rebuilt from angles every frame so nothing drifts; roll goes on last so it tilts the picture, not the flight path
            transform.rotation = heading * Quaternion.Euler(0f, 0f, Roll);

            // horizontal moves follow where the camera faces; up and down stay vertical even while pitched
            Vector3 step = heading * new Vector3(move.x, 0f, move.z) + Vector3.up * move.y;
            Vector3 position = transform.position + Vector3.ClampMagnitude(step, 1f) * (MoveSpeed * boost * deltaTime);
            transform.position = origin + Vector3.ClampMagnitude(position - origin, MaxDistance);
        }

        static Vector2 DeadZone(Vector2 stick) => stick.magnitude < StickDeadZone ? Vector2.zero : stick;

        static void SetCursorLocked(bool locked)
        {
            var mode = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState == mode) return;
            Cursor.lockState = mode;
            Cursor.visible = !locked;
        }
    }
}
