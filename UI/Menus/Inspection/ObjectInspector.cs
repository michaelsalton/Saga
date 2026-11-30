using Saga.Gameplay;
using UnityEngine;

namespace Saga.UI
{
    // opens the inspection screen when the player uses an Inspectable; sits on the Game UI next to NoteReader
    [DisallowMultipleComponent]
    public class ObjectInspector : MonoBehaviour
    {
        [SerializeField] UIRoot uiRoot;
        [SerializeField] Interactor interactor;

        InspectionScreen screen;

        void Awake()
        {
            if (uiRoot == null) uiRoot = GetComponent<UIRoot>();
            // a prefab can't hold a reference to the scene's player, so an empty field finds it instead
            if (interactor == null) interactor = FindAnyObjectByType<Interactor>();
            if (interactor == null)
            {
                Debug.LogWarning("[ObjectInspector] No Interactor in the scene; objects can't be inspected.", this);
                enabled = false;
                return;
            }
            screen = new InspectionScreen();
        }

        void OnEnable()
        {
            if (interactor != null) interactor.Interacted += OnInteracted;
        }

        void OnDisable()
        {
            if (interactor != null) interactor.Interacted -= OnInteracted;
        }

        void OnInteracted(IInteractable target)
        {
            if (target is not Inspectable inspectable) return;
            screen.SetTarget(inspectable);
            uiRoot.Screens.Push(screen);
        }
    }
}
