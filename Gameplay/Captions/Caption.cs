using UnityEngine;
using UnityEngine.Localization;

namespace Saga.Gameplay
{
    // one line of on-screen text for one sound; localized from the start, so there's no plain-string field to migrate later
    [CreateAssetMenu(menuName = "Saga/Caption")]
    public class Caption : ScriptableObject
    {
        // the order of the settings toggles: players turn dialogue text and sound descriptions on separately
        public enum Kind { Speech, Sound }

        [SerializeField] Kind kind;
        // who is talking; leave empty for a narrator or when the scene already makes it obvious
        [SerializeField] LocalizedString speaker;
        // Speech: the words as spoken. Sound: what the sound means, e.g. "door slams", without brackets; the HUD adds them
        [SerializeField] LocalizedString text;

        // virtual so a caption can come from somewhere other than a table, e.g. text typed into the debug console
        public virtual Kind CaptionKind => kind;

        // in the language selected now; null when there's nothing to show
        public virtual string ResolveSpeaker() => speaker == null || speaker.IsEmpty ? null : speaker.GetLocalizedString();

        public virtual string ResolveText() => text == null || text.IsEmpty ? null : text.GetLocalizedString();
    }
}
