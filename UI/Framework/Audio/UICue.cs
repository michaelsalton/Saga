using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // sound bank entries store the cue as its number, so new cues go on the end or every existing entry shifts to the wrong sound
    public enum UICue { Move, Submit, Back, ValueStep, TabSwitch, Denied, Notify }

    // sent by the element that knows what just happened; bubbles to whoever plays sounds, so no component touches audio
    public class UICueEvent : EventBase<UICueEvent>
    {
        public UICue Cue { get; private set; }
        // where a value sits in its range, 0..1, for feedback that follows it, e.g. a slider tick rising in pitch; negative when there's no range
        public float Position { get; private set; }

        // every cue sent, for feedback that isn't tied to a panel, e.g. controller rumble; cleared each play session
        public static event Action<UICue> Sent;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Sent = null;

        public UICueEvent() => Configure();

        public static void Send(VisualElement target, UICue cue, float position = -1f)
        {
            using (var cueEvent = GetPooled())
            {
                cueEvent.Cue = cue;
                cueEvent.Position = position;
                // the dispatcher builds the bubble path from the target; without one the event reaches no listener
                cueEvent.target = target;
                target.SendEvent(cueEvent);
            }
            Sent?.Invoke(cue);
        }

        protected override void Init()
        {
            base.Init();
            Configure();
        }

        // pooled events are wiped by Init before reuse, so the flag is set again every time
        void Configure()
        {
            bubbles = true;
            Position = -1f;
        }
    }
}
