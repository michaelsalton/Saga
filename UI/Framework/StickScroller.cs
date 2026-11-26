using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // scrolls a page that can't take focus, so a gamepad can read past the bottom of a long note
    public class StickScroller
    {
        readonly ScrollView page;
        readonly InputAction scrollAction;
        // several scrollers can share one action, e.g. one per tab; only the one on screen should move
        readonly Func<bool> isActive;
        readonly float pixelsPerSecond;

        public StickScroller(ScrollView page, InputAction scrollAction, Func<bool> isActive, float pixelsPerSecond = 900f)
        {
            this.page = page;
            this.scrollAction = scrollAction;
            this.isActive = isActive;
            this.pixelsPerSecond = pixelsPerSecond;
            // element-scheduled, so it only ticks while the page is attached to a panel and stops when its screen pops
            page.schedule.Execute(Tick).Every(0);
        }

        void Tick(TimerState timer)
        {
            if (!scrollAction.enabled || !isActive()) return;
            float stick = scrollAction.ReadValue<Vector2>().y;
            if (stick == 0f) return;
            // milliseconds since the last tick, so the speed holds steady at any frame rate
            float seconds = timer.deltaTime / 1000f;
            // stick up reads positive, but the scroller's value grows toward the bottom of the page
            page.verticalScroller.value -= stick * pixelsPerSecond * seconds;
        }
    }
}
