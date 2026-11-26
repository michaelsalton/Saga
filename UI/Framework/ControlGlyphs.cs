using System;
using UnityEngine;

namespace Saga.UI
{
    // button art for control hints, one list per pad style plus keyboard and mouse; anything missing draws as a text keycap
    [CreateAssetMenu(menuName = "Saga/UI/Control Glyphs", fileName = "ControlGlyphs")]
    public class ControlGlyphs : ScriptableObject
    {
        [Serializable]
        public struct Glyph
        {
            [Tooltip("The control's path below the device, as a binding writes it: buttonSouth, dpad/up, leftButton, space, escape, w.")]
            public string control;
            public Sprite sprite;
        }

        [SerializeField] Glyph[] xbox = Array.Empty<Glyph>();
        [SerializeField] Glyph[] playStation = Array.Empty<Glyph>();
        [SerializeField] Glyph[] mouse = Array.Empty<Glyph>();
        // a player can rebind to any key, so this list can have gaps; those keys fall back to the keycap
        [SerializeField] Glyph[] keyboard = Array.Empty<Glyph>();

        public Sprite Find(string bindingPath, GamepadStyle style)
        {
            if (string.IsNullOrEmpty(bindingPath)) return null;
            int separator = bindingPath.IndexOf('/');
            if (separator < 0) return null;
            string control = bindingPath.Substring(separator + 1);

            if (bindingPath.StartsWith("<Mouse>")) return Lookup(mouse, control);
            if (bindingPath.StartsWith("<Keyboard>")) return Lookup(keyboard, control);
            if (!bindingPath.StartsWith("<Gamepad>")) return null;
            // a PlayStation list with a gap shows the Xbox art for that control rather than falling to text
            if (style == GamepadStyle.PlayStation) return Lookup(playStation, control) ?? Lookup(xbox, control);
            return Lookup(xbox, control);
        }

        // twenty-odd entries, searched only when a hint refreshes, so a dictionary would buy nothing
        static Sprite Lookup(Glyph[] glyphs, string control)
        {
            foreach (var glyph in glyphs)
            {
                if (glyph.sprite != null && glyph.control == control) return glyph.sprite;
            }
            return null;
        }
    }
}
