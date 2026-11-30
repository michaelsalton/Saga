using UnityEngine;

namespace Saga.Gameplay
{
    // use instead of Interactable, never beside it: the Interactor picks whichever IInteractable it finds first; add InteractionEvents for extra effects
    [DisallowMultipleComponent]
    public class Readable : MonoBehaviour, IInteractable, ICollectible
    {
        [SerializeField] string prompt = "Read";
        [SerializeField] NoteAsset note;

        public string Prompt => prompt;
        public NoteAsset Note => note;
        // asked of the journal instead of a local flag, so New Game's Clear and duplicate Readables of one note both stay right
        public bool IsCollected => Journal.Contains(note);

        // runs in the editor on load and on every inspector change, so an empty slot shows up before Play
        void OnValidate()
        {
            if (note == null) Debug.LogWarning($"[Readable] '{name}' has no note assigned; interacting with it will do nothing.", this);
        }

        // Gameplay can't see Saga.UI, so the note opens from Interactor.Interacted; only the pickup is recorded here
        public void Interact(Interactor interactor)
        {
            // OnValidate only runs in the editor; a build still needs to say why the press did nothing
            if (note == null)
            {
                Debug.LogWarning($"[Readable] '{name}' was used but has no note assigned.", this);
                return;
            }
            // only the first read collects; picking it up again off the desk shouldn't announce anything
            if (Journal.Add(note)) Notifications.Post(new Notification(GameplayStrings.Get("notify.item_collected"), note.Title, note.Image));
            // every read, not only the first: entries added to the note after it was collected still unlock; already-unlocked ones stay quiet
            Glossary.UnlockAndNotify(note.GlossaryEntries);
        }
    }
}
