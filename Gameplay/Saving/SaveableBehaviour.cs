using UnityEngine;

namespace Saga.Gameplay
{
    // the register/unregister timing every scene saveable needs, so a subclass only writes Capture and Restore
    public abstract class SaveableBehaviour : MonoBehaviour, ISaveable
    {
        bool started;

        public abstract string SaveKey { get; }
        public abstract string Capture();
        public abstract void Restore(string json);

        // Start, not OnEnable: registering can restore on the spot, and a restore may need other components' Awake to have run
        protected virtual void Start()
        {
            started = true;
            SaveSystem.Register(this);
        }

        // Start runs once, so a disable/enable cycle registers again from here
        protected virtual void OnEnable()
        {
            if (started) SaveSystem.Register(this);
        }

        protected virtual void OnDisable() => SaveSystem.Unregister(this);
    }
}
