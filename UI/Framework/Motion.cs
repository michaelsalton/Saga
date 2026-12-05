using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public static class Motion
    {
        // anything under this many pixels from where it already is stays put, so per-frame tracking doesn't restart a transition every frame
        public const float SettleDistance = 0.5f;

        // the shake on a refused press: offsets in pixels, one per step
        static readonly float[] ShakeOffsets = { 3f, -3f, 2f, -2f, 1f, 0f };
        const long ShakeStepMilliseconds = 25;

        // which request last touched an element's class, so an older removal doesn't undo a newer request
        class Generation
        {
            public int Value;
        }

        static readonly ConditionalWeakTable<VisualElement, Generation> generations = new();

        // sets values that would otherwise animate, e.g. an underline's first placement, which should appear in place rather than fly in from the corner;
        // snapClass is the element's own USS class that switches its movement transitions off
        public static void Snap(VisualElement element, string snapClass) => HoldClass(element, snapClass);

        // starts an element in the state fromClass describes and lets its USS transitions carry it to its normal state, e.g. a screen fading in
        public static void EnterFrom(VisualElement element, string fromClass) => HoldClass(element, fromClass);

        // stops a pending EnterFrom or Snap from removing its class later, for when the class has been put on again to leave
        public static void Cancel(VisualElement element) => generations.GetOrCreateValue(element).Value++;

        // the longest transition on the element as USS resolves it, so timers can wait out a transition without repeating its length in code
        public static float TransitionSeconds(VisualElement element)
        {
            float longest = 0f;
            foreach (var duration in element.resolvedStyle.transitionDuration)
            {
                float seconds = duration.unit == TimeUnit.Millisecond ? duration.value / 1000f : duration.value;
                longest = Mathf.Max(longest, seconds);
            }
            return longest;
        }

        // a quick side-to-side shake, for a press that did nothing, e.g. a slider already at its end
        public static void Shake(VisualElement element)
        {
            int step = 0;
            IVisualElementScheduledItem shake = null;
            shake = element.schedule.Execute(() =>
            {
                if (step < ShakeOffsets.Length)
                {
                    element.style.translate = new Translate(ShakeOffsets[step++], 0f);
                    return;
                }
                // back to whatever USS says, so the shake leaves nothing behind
                element.style.translate = StyleKeyword.Null;
                shake.Pause();
            }).Every(ShakeStepMilliseconds);
        }

        // moves an absolutely positioned element over rect, given in its parent's local space; returns whether anything changed
        public static bool Cover(VisualElement element, Rect rect)
        {
            // translate is applied on top of where layout put it, so the offset is measured from there
            Vector2 offset = rect.position - element.layout.position;
            var current = element.style.translate.value;
            bool changed = Mathf.Abs(current.x.value - offset.x) > SettleDistance
                || Mathf.Abs(current.y.value - offset.y) > SettleDistance
                || Mathf.Abs(element.style.width.value.value - rect.width) > SettleDistance
                || Mathf.Abs(element.style.height.value.value - rect.height) > SettleDistance;
            if (!changed) return false;
            element.style.translate = new Translate(offset.x, offset.y);
            element.style.width = rect.width;
            element.style.height = rect.height;
            return true;
        }

        static void HoldClass(VisualElement element, string className)
        {
            element.AddToClassList(className);
            var generation = generations.GetOrCreateValue(element);
            int mine = ++generation.Value;
            int startFrame = Time.frameCount;
            IVisualElementScheduledItem removal = null;
            // two frames on, not the next tick: a class added after this frame's style pass (from a layout callback, say) is first resolved next frame,
            // and it has to still be there when it is, or there's no starting state to transition from
            removal = element.schedule.Execute(() =>
            {
                if (Time.frameCount <= startFrame + 1) return;
                if (generation.Value == mine) element.RemoveFromClassList(className);
                removal.Pause();
            }).Every(0);
        }
    }
}
