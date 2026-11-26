using UnityEngine;

namespace Saga.Gameplay
{
    // a named shape over time for both motors, so callers ask for "landing" instead of writing motor speeds
    [CreateAssetMenu(menuName = "Saga/Rumble Effect")]
    public class RumbleEffect : ScriptableObject
    {
        [Min(0.01f)]
        [SerializeField] float duration = 0.2f;
        // the heavy motor in the left grip: a slow, deep shake for impacts, engines, explosions
        [SerializeField] AnimationCurve lowFrequency = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        // the light motor in the right grip: a fast buzz for texture, gunfire, a ticking clock
        [SerializeField] AnimationCurve highFrequency = AnimationCurve.Linear(0f, 0.5f, 1f, 0f);

        public float Duration => duration;

        // time 0..1 across the effect; the curves are authored in that normalized time so a duration change keeps the shape
        public float LowAt(float normalizedTime) => Mathf.Clamp01(lowFrequency.Evaluate(normalizedTime));

        public float HighAt(float normalizedTime) => Mathf.Clamp01(highFrequency.Evaluate(normalizedTime));
    }
}
