using System;
using UnityEngine;

namespace Saga.Gameplay
{
    // referenced rather than required, so it can sit with the other saveables on the SaveController's object
    [DisallowMultipleComponent]
    public class PlayerSaveable : SaveableBehaviour
    {
        [Serializable]
        class State
        {
            public Vector3 position;
            // yaw only; the body never pitches, and the head's pitch isn't worth restoring
            public float yaw;
        }

        [SerializeField] PlayerMotor player;

        public override string SaveKey => "player";

        public override string Capture()
        {
            // thrown rather than skipped: SaveSystem logs it and keeps the last good section instead of saving a position of zero
            if (player == null) throw new InvalidOperationException("No player assigned.");
            return JsonUtility.ToJson(new State
            {
                position = player.transform.position,
                yaw = player.transform.eulerAngles.y,
            });
        }

        public override void Restore(string json)
        {
            if (player == null) throw new InvalidOperationException("No player assigned.");
            var state = JsonUtility.FromJson<State>(json);
            // through the motor, which moves the CharacterController safely instead of fighting it for the transform
            player.Teleport(state.position, Quaternion.Euler(0f, state.yaw, 0f));
        }
    }
}
