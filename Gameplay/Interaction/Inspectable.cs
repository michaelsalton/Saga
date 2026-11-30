using UnityEngine;

namespace Saga.Gameplay
{
    // an object the player picks up and turns over in their hands; something may be written on one side
    [DisallowMultipleComponent]
    public class Inspectable : MonoBehaviour, IInteractable, ICollectible
    {
        [SerializeField] string prompt = "Inspect";
        [Tooltip("Shown above the object while it's held. Optional.")]
        [SerializeField] string title;
        [Tooltip("A line or two under the title. Rich text tags like <b> work. Optional.")]
        [TextArea(2, 6)]
        [SerializeField] string description;

        [Header("Hidden Note")]
        [Tooltip("Added to the journal when the player turns the marked side toward themselves. Optional.")]
        [SerializeField] NoteAsset hiddenNote;
        [Tooltip("Which side the note is on, in this object's own axes: (0, 0, -1) is its back.")]
        [SerializeField] Vector3 hiddenNoteSide = Vector3.back;
        [Tooltip("How squarely the side has to face the player, in degrees, before they notice the note.")]
        [Range(5f, 90f)]
        [SerializeField] float revealAngle = 35f;

        [Tooltip("Glossary entries unlocked the first time the object is inspected.")]
        [SerializeField] GlossaryEntry[] glossaryEntries;

        public string Prompt => prompt;
        public string Title => title;
        public string Description => description;
        public NoteAsset HiddenNote => hiddenNote;
        public Vector3 HiddenNoteSide => hiddenNoteSide.sqrMagnitude > 0f ? hiddenNoteSide.normalized : Vector3.back;
        public float RevealAngle => revealAngle;
        // the HUD's collected dot: an object with a note stays marked until the note is found; one without has nothing to collect
        public bool IsCollected => hiddenNote == null || Journal.Contains(hiddenNote);

        // Gameplay can't see Saga.UI, so the inspection screen opens from Interactor.Interacted; only what's learned is recorded here
        public void Interact(Interactor interactor) => Glossary.UnlockAndNotify(glossaryEntries);

        // false when there's no note or it was already found, so the screen only announces a first discovery
        public bool RevealHiddenNote()
        {
            if (hiddenNote == null || !Journal.Add(hiddenNote)) return false;
            Notifications.Post(new Notification(GameplayStrings.Get("notify.item_collected"), hiddenNote.Title, hiddenNote.Image));
            Glossary.UnlockAndNotify(hiddenNote.GlossaryEntries);
            return true;
        }
    }
}
