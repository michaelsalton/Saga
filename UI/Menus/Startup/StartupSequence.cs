using System;
using UnityEngine;

namespace Saga.UI
{
    // the cards shown before the main menu: studio logos, a title card, disclaimers; the game owns the asset, so Saga never needs to know any names
    [CreateAssetMenu(menuName = "Saga/UI/Startup Sequence", fileName = "StartupSequence")]
    public class StartupSequence : ScriptableObject
    {
        public enum Kind { Message, Brightness, Subtitles }

        // a class, not a struct, so a card added in the Inspector starts from these defaults instead of all zeros
        [Serializable]
        public class Card
        {
            [Tooltip("Message: a logo and text. Brightness: a calibration screen with the Brightness slider. Subtitles: asks whether to show subtitles. Brightness and Subtitles wait for Continue and save the setting.")]
            public Kind kind;
            [Tooltip("Shown only the first time the game runs on this machine, e.g. setup cards or a one-time notice.")]
            public bool firstLaunchOnly;
            [Tooltip("A logo or picture, drawn above the text. Optional.")]
            public Texture2D image;
            [Tooltip("Large text, e.g. a studio name when there's no logo. Rich text tags like <b> work.")]
            public string heading;
            [Tooltip("Smaller text under the heading, e.g. a disclaimer. Rich text tags like <b> work.")]
            [TextArea(3, 10)]
            public string body;
            [Tooltip("Seconds the card stays fully shown between its fades. Ignored when Wait For Press is on.")]
            [Min(0f)]
            public float holdSeconds = 3f;
            [Tooltip("Stays up, with a prompt, until the player presses a button. For text they should read, like a photosensitivity warning, or a title card.")]
            public bool waitForPress;
            [Tooltip("Replaces \"Press any button to continue\" on a Wait For Press card, e.g. \"Press Start\" on a title card.")]
            public string prompt;
            [Tooltip("Played as the card starts to fade in, on the Music bus, e.g. a studio sting. Optional.")]
            public AudioClip sound;
            [Tooltip("A button press fades the card out early.")]
            public bool skippable = true;
            [Tooltip("Fills the screen behind the card.")]
            public Color background = Color.black;
        }

        [Tooltip("Seconds each card takes to fade in, and again to fade out.")]
        [Min(0f)]
        public float fadeSeconds = 0.75f;
        [Tooltip("Seconds of plain background before the first card, so it doesn't pop in while the game is still starting up.")]
        [Min(0f)]
        public float leadInSeconds = 0.5f;
        [Tooltip("Untick to go straight to the main menu when entering Play mode in the editor. Builds always show the cards.")]
        public bool playInEditor = true;
        [Tooltip("Shown in order. A Message card with no image, heading or body is skipped.")]
        public Card[] cards = Array.Empty<Card>();
    }
}
