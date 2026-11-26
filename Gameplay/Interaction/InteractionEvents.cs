using UnityEngine;
using UnityEngine.Events;

namespace Saga.Gameplay
{
    // put beside a Readable or any other IInteractable to hang extra effects on its use, e.g. a note that also unlocks a door
    public class InteractionEvents : MonoBehaviour, IInteractionListener
    {
        [SerializeField] UnityEvent interacted;

        public void OnInteracted(Interactor interactor) => interacted.Invoke();
    }
}
