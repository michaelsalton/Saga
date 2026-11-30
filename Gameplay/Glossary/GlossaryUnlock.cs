using UnityEngine;

namespace Saga.Gameplay
{
    // unlocks glossary entries when the player walks into this trigger, or when something calls Unlock, e.g. an interaction's UnityEvent
    public class GlossaryUnlock : MonoBehaviour
    {
        [SerializeField] GlossaryEntry[] entries;
        [Tooltip("Unlock when the player enters this object's trigger collider. Off: only when Unlock is called.")]
        [SerializeField] bool unlockOnTriggerEnter = true;

        public void Unlock() => Glossary.UnlockAndNotify(entries);

        void OnTriggerEnter(Collider other)
        {
            // the CharacterController is on the player's root, the same object as PlayerMotor
            if (unlockOnTriggerEnter && other.GetComponentInParent<PlayerMotor>() != null) Unlock();
        }
    }
}
