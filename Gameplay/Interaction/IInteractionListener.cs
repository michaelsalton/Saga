namespace Saga.Gameplay
{
    // reacts to a use without competing to be the target: the Interactor picks one IInteractable, then tells every listener beside it
    public interface IInteractionListener
    {
        void OnInteracted(Interactor interactor);
    }
}
