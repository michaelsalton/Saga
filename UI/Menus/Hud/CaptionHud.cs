using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // bottom-centre lines for posted captions, filtered and sized by the player's caption settings
    [DisallowMultipleComponent]
    public class CaptionHud : MonoBehaviour
    {
        const string ColumnClass = "captions";
        const string LineClass = "caption";
        // one class per CaptionSize step; Hud.uss sets each one's font size
        const string SizeClassPrefix = "captions--size-";
        const int SizeSteps = 4;

        // a line stays up at least long enough to read: 15 characters a second is a slow, comfortable reading pace, plus a second to notice it appeared
        [Range(8f, 25f)]
        [SerializeField] float charactersPerSecond = 15f;
        [SerializeField] float noticeSeconds = 1f;
        // more than this and the oldest goes; a wall of text covers the scene and nobody reads the top of it
        [Range(1, 5)]
        [SerializeField] int maxLines = 3;
        [SerializeField] UIRoot uiRoot;

        class Line
        {
            public Caption Caption;
            public Label Label;
            public float RemainingSeconds;
        }

        readonly List<Line> lines = new();
        VisualElement column;

        void Awake()
        {
            column = new VisualElement { pickingMode = PickingMode.Ignore };
            column.AddToClassList(ColumnClass);
            uiRoot.Hud.Add(column, withinSafeArea: true);
            ApplySize();
        }

        void OnDestroy() => uiRoot.Hud.Remove(column);

        void OnEnable()
        {
            Captions.Posted += OnPosted;
            GameSettings.Current.Changed += OnSettingChanged;
        }

        void OnDisable()
        {
            Captions.Posted -= OnPosted;
            GameSettings.Current.Changed -= OnSettingChanged;
        }

        void OnPosted(Caption caption, float soundSeconds)
        {
            if (!IsWanted(caption.CaptionKind)) return;
            string text = Format(caption);
            if (string.IsNullOrEmpty(text)) return;
            // the sound's length when it's long enough to read, otherwise the reading time
            float seconds = Mathf.Max(soundSeconds, noticeSeconds + text.Length / charactersPerSecond);

            // a sound that repeats (a dog barking, a radio) keeps one line alive instead of stacking copies of it
            var existing = lines.Find(line => line.Caption == caption);
            if (existing != null)
            {
                existing.RemainingSeconds = Mathf.Max(existing.RemainingSeconds, seconds);
                existing.Label.text = text;
                return;
            }

            if (lines.Count >= maxLines) Remove(0);
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(LineClass);
            column.Add(label);
            lines.Add(new Line { Caption = caption, Label = label, RemainingSeconds = seconds });
        }

        void Update()
        {
            // keyed to the audio, not to time scale: a paused game pauses its sounds, so the line for one cut off mid-sentence waits for it
            if (AudioListener.pause) return;
            float deltaTime = Time.unscaledDeltaTime;
            // backwards, so removing an expired line doesn't skip the one after it
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                lines[i].RemainingSeconds -= deltaTime;
                if (lines[i].RemainingSeconds <= 0f) Remove(i);
            }
        }

        void OnSettingChanged(string setting)
        {
            if (setting == nameof(GameSettings.CaptionSize)) ApplySize();
            // turned off mid-line, it should go now rather than when it would have expired
            if (setting != nameof(GameSettings.Subtitles) && setting != nameof(GameSettings.SoundCaptions)) return;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (!IsWanted(lines[i].Caption.CaptionKind)) Remove(i);
            }
        }

        static bool IsWanted(Caption.Kind kind) =>
            kind == Caption.Kind.Speech ? GameSettings.Current.Subtitles : GameSettings.Current.SoundCaptions;

        // read when posted, in the language selected at that moment; a line is on screen for seconds, so it never needs to follow a language change
        static string Format(Caption caption)
        {
            string text = caption.ResolveText();
            if (string.IsNullOrEmpty(text)) return null;
            if (caption.CaptionKind == Caption.Kind.Sound) return UIStrings.Get("captions.sound_format", text);
            string speaker = caption.ResolveSpeaker();
            if (string.IsNullOrEmpty(speaker)) return text;
            return UIStrings.Get("captions.speech_format", speaker, text);
        }

        void ApplySize()
        {
            int size = Mathf.Clamp(GameSettings.Current.CaptionSize, 0, SizeSteps - 1);
            for (int i = 0; i < SizeSteps; i++) column.EnableInClassList(SizeClassPrefix + i, i == size);
        }

        void Remove(int index)
        {
            lines[index].Label.RemoveFromHierarchy();
            lines.RemoveAt(index);
        }
    }
}
