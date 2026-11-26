namespace Saga.Gameplay
{
    public interface ISaveable
    {
        // stable across builds and unique in the game: it's how a file finds this system's data again
        string SaveKey { get; }
        string Capture();
        void Restore(string json);
    }
}
