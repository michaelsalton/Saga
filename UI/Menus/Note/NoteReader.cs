using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class NoteReader : MonoBehaviour
    {
        [SerializeField] InputActionAsset controls;
        [SerializeField] UIRoot uiRoot;
        [SerializeField] Interactor interactor;
        [SerializeField] VisualTreeAsset noteTemplate;

        NoteScreen noteScreen;

        void Awake()
        {
            // a prefab can't hold a reference to the scene's player, so an empty field finds it instead
            if (interactor == null) interactor = FindAnyObjectByType<Interactor>();
            if (interactor == null)
            {
                Debug.LogWarning("[NoteReader] No Interactor in the scene; notes can't be read.", this);
                enabled = false;
                return;
            }
            var scrollAction = controls.FindAction("UI/ScrollPage", throwIfNotFound: true);
            noteScreen = new NoteScreen(noteTemplate, scrollAction);
            uiRoot.Screens.Prewarm(new UIScreen[] { noteScreen });
        }

        void OnEnable() => interactor.Interacted += OnInteracted;

        void OnDisable() => interactor.Interacted -= OnInteracted;

        void OnInteracted(IInteractable target)
        {
            if (target is not Readable readable || readable.Note == null) return;
            noteScreen.SetNote(readable.Note);
            uiRoot.Screens.Push(noteScreen);
        }
    }
}
