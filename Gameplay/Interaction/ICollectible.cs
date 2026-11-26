namespace Saga.Gameplay
{
    // separate from IInteractable: doors and switches have no "collected" state to report
    public interface ICollectible
    {
        bool IsCollected { get; }
    }
}
