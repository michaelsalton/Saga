using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;

namespace Saga.UI
{
    public enum InputKind { KeyboardMouse, Gamepad }

    // which face-button art to show; anything that isn't a PlayStation pad gets the Xbox set
    public enum GamepadStyle { Xbox, PlayStation }

    public static class ActiveInput
    {
        // anything smaller is stick drift or sensor jitter, not a person picking up the device
        const float NoiseThreshold = 0.1f;

        public static InputKind Current { get; private set; }
        public static GamepadStyle Style { get; private set; }
        public static InputActionAsset Actions { get; private set; }
        public static ControlGlyphs Glyphs { get; private set; }
        public static event Action Changed;

        // statics survive between play sessions when domain reload is off, so reset them before each one
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            Current = InputKind.KeyboardMouse;
            Style = GamepadStyle.Xbox;
            Actions = null;
            Glyphs = null;
            Changed = null;
            InputSystem.onEvent -= OnInputEvent;
            InputSystem.onEvent += OnInputEvent;
        }

        // hints built before the asset arrived showed nothing, so they need a second pass
        public static void SetActions(InputActionAsset actions)
        {
            Actions = actions;
            Changed?.Invoke();
        }

        public static void SetGlyphs(ControlGlyphs glyphs)
        {
            Glyphs = glyphs;
            Changed?.Invoke();
        }

        // a rebind changes what every hint should say without changing the device
        public static void RefreshBindings() => Changed?.Invoke();

        // the first binding for the device in use, or -1 when the action has none for it
        public static int BindingIndex(InputAction action)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                if (MatchesCurrent(action.bindings[i].effectivePath)) return i;
            }
            return -1;
        }

        public static string BindingText(InputAction action)
        {
            int bindingIndex = BindingIndex(action);
            return bindingIndex >= 0 ? action.GetBindingDisplayString(bindingIndex) : action.GetBindingDisplayString();
        }

        // null for anything the glyph asset has no art for; the hint falls back to a text keycap
        public static Sprite Glyph(string bindingPath) => Glyphs != null ? Glyphs.Find(bindingPath, Style) : null;

        static bool MatchesCurrent(string path)
        {
            if (Current == InputKind.Gamepad) return path.StartsWith("<Gamepad>");
            // a mouse button is a keyboard-and-mouse hint too
            return path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");
        }

        static void OnInputEvent(InputEventPtr inputEvent, InputDevice device)
        {
            // connect, disconnect and text events carry no control values
            if (!inputEvent.IsA<StateEvent>() && !inputEvent.IsA<DeltaStateEvent>()) return;
            var kind = device is Gamepad ? InputKind.Gamepad : InputKind.KeyboardMouse;
            // DualSense derives from DualShockGamepad, so this one check covers both PlayStation pads
            var style = device is DualShockGamepad ? GamepadStyle.PlayStation : GamepadStyle.Xbox;
            // a key press says nothing about which pad is plugged in, so the last pad's style stands
            if (kind == InputKind.KeyboardMouse) style = Style;
            // runs for every mouse move, so bail before the control scan when nothing would change
            if (kind == Current && style == Style) return;
            if (!HasRealChange(inputEvent, device)) return;
            Current = kind;
            Style = style;
            Changed?.Invoke();
        }

        static bool HasRealChange(InputEventPtr inputEvent, InputDevice device)
        {
            // foreach rather than Any() so the struct enumerator isn't boxed into a per-event allocation
            foreach (var control in inputEvent.EnumerateChangedControls(device, NoiseThreshold)) return true;
            return false;
        }
    }
}
