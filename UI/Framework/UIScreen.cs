using System;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class UIScreen
    {
        // on every screen root; popups anchor to it so they draw over the whole screen
        public const string ScreenClass = "screen";
        // put on the element a screen focuses first, so UXML decides instead of an override
        public const string DefaultFocusClass = "default-focus";
        // anything a player can navigate to; hovering it with the mouse moves focus there
        public const string MenuItemClass = "menu-item";
        // on a screen while it's out of sight or on its way in or out; Framework.uss fades and slides it
        public const string HiddenClass = "screen--hidden";
        // on a screen left showing under one that KeepsScreenBelowShown, e.g. the settings categories beside an open settings page
        public const string BehindClass = "screen--behind";
        // switches the screen's fade off for a moment, so a swap between two screens happens in one frame
        const string SnapClass = "screen--snap";

        // a just-opened screen's items arrive this far apart, from this far toward the screen edge, each taking this long
        const float StaggerSeconds = 0.025f;
        const int StaggerMaxSteps = 8;
        const float ItemEnterDistance = 12f;
        // matches --duration-slow; set here because the items are moved from code, see StaggerItems
        const float ItemEnterSeconds = 0.25f;

        public VisualElement Root { get; }
        public ScreenStack Stack { get; internal set; }
        public virtual bool BlocksGameplayInput => true;
        // an opaque screen covers the scene, so effects drawn on the scene behind it are wasted
        public virtual bool HidesScene => false;
        // a screen drawn over the game is blurred behind by default; one that is about looking at the game, like photo mode, turns it off
        public virtual bool BlursScene => true;
        // true while the screen is listening for a raw press, e.g. a rebind, so menu shortcuts must leave it alone
        public virtual bool IsCapturingInput => false;
        // drawn over the screen below instead of replacing it; that screen stays visible but disabled, e.g. behind a confirmation
        public virtual bool IsOverlay => false;
        // opened beside the screen below rather than in place of it: that screen stays on screen and clickable, but the one on top has focus.
        // Unlike an overlay, the screen below isn't disabled, so the player can click back into it
        public virtual bool KeepsScreenBelowShown => false;
        // false for a screen that must cover what's behind it from its first frame, e.g. the startup splash over the main menu; it still fades out
        protected virtual bool FadesIn => true;
        protected virtual Focusable DefaultFocus => Root.Q(className: DefaultFocusClass);

        // same moment as OnClosed, for code that composes screens instead of subclassing them
        public event Action Closed;

        Focusable lastFocused;
        // set only when an overlay disabled this screen, so uncovering doesn't re-enable a root its owner disabled on purpose
        bool disabledByOverlay;
        // set while a screen that KeepsScreenBelowShown sits on this one, so uncovering doesn't fade it in again: it never left
        bool stayedBehind;
        // the timer finishing a fade-out, cancelled if the screen comes back first
        IVisualElementScheduledItem pendingLeave;
        // bumped whenever a fade-out starts or is called off, so a timer from an earlier one can tell it's stale
        int leaveCount;
        VisualElement exitBlocker;
        IVisualElementScheduledItem stagger;
        readonly System.Collections.Generic.List<VisualElement> staggered = new();

        public UIScreen(VisualTreeAsset template) : this(template.Instantiate()) { }

        // for screens built in code, which need no template asset assigned anywhere
        protected UIScreen(VisualElement root)
        {
            Root = root;
            // a TemplateContainer has no size of its own; this class stretches it over the layer
            Root.AddToClassList(ScreenClass);
            // lets an element find the screen it belongs to, e.g. so a shortcut only fires on the top screen
            Root.userData = this;
            Root.RegisterCallback<FocusOutEvent>(OnFocusOut);
            // hover moves focus, so a gamepad picks up from wherever the mouse last was
            Root.Query(className: MenuItemClass).ForEach(RegisterMenuItem);
        }

        // the constructor only finds items already in the UXML; anything built later has to come through here
        // the class too, so items built in code are found the same way as UXML ones, e.g. by wrap-around navigation
        public static void RegisterMenuItem(VisualElement item)
        {
            item.AddToClassList(MenuItemClass);
            item.RegisterCallback<PointerEnterEvent>(_ => Hover(item));
        }

        // return true to consume Back yourself, e.g. to close an open dropdown first
        public virtual bool HandleBack() => false;

        // only from the top screen: a screen still fading out after closing can be clicked for a moment, and must not open or close anything then
        protected void Open(UIScreen screen)
        {
            if (Stack?.Top == this) Stack.Push(screen);
        }

        protected void Close()
        {
            if (Stack?.Top == this) Stack.Pop();
        }

        // runs when the screen enters the stack, not when backing out of a sub-screen uncovers it
        protected virtual void OnOpened() { }

        // runs when the screen leaves the stack, not when a sub-screen covers it
        protected virtual void OnClosed() { }

        // opening: a fresh entry to the stack, which also brings the menu items in one after another; instant: swapped in for another screen with no fade
        internal void Show(bool opening = false, bool instant = false)
        {
            CancelLeave();
            bool uncoveredByOverlay = disabledByOverlay;
            bool wasOnScreen = uncoveredByOverlay || stayedBehind;
            stayedBehind = false;
            Root.RemoveFromClassList(BehindClass);
            if (disabledByOverlay)
            {
                Root.SetEnabled(true);
                disabledByOverlay = false;
            }
            Root.style.display = DisplayStyle.Flex;
            // the snap class is still on when the hidden class comes off, so the opacity jumps instead of transitioning from 0
            if (instant) Motion.Snap(Root, SnapClass);
            // a swap undone within its two frames bumps Motion's generation, and the snap's own removal would then never come
            else Root.RemoveFromClassList(SnapClass);
            // a dialog closing over it doesn't make it appear: it was on screen all along
            if (!instant && !wasOnScreen && FadesIn) Motion.EnterFrom(Root, HiddenClass);
            else Root.RemoveFromClassList(HiddenClass);
            if (opening && FadesIn) StaggerItems();
            // deferred a tick: an element whose display just changed can't take focus until styles resolve
            Root.schedule.Execute(RestoreFocus);
        }

        internal void Hide(bool instant = false)
        {
            RememberFocus();
            Leave(() => Root.style.display = DisplayStyle.None, instant);
        }

        // fades out, or with instant goes this frame, then runs done, e.g. to take the screen off the layer; Show in the meantime calls it off
        internal void Leave(Action done, bool instant = false)
        {
            Motion.Cancel(Root);
            // the fade-out needs its transition back, even if a swap's snap is still on
            if (!instant) Root.RemoveFromClassList(SnapClass);
            Root.AddToClassList(HiddenClass);
            FinishStagger();
            CancelLeave();
            // read from the resolved style so Framework.uss is the only place the fade's length is set
            float seconds = instant ? 0f : Motion.TransitionSeconds(Root);
            // off the panel nothing animates, and the scheduler wouldn't run the timer
            if (seconds <= 0f || Root.panel == null)
            {
                done();
                return;
            }
            // the screen is still drawn while it fades; this swallows clicks meant for whatever is now on top
            Root.hierarchy.Add(ExitBlocker);
            int leave = leaveCount;
            IVisualElementScheduledItem timer = null;
            timer = Root.schedule.Execute(() =>
            {
                // paused before done, which may take the root off the panel: an item whose element detaches while it runs is
                // still counted as active, and would run again when the screen is next opened, closing it straight away
                timer.Pause();
                // a reopen since this started has already called it off
                if (leave != leaveCount) return;
                pendingLeave = null;
                ExitBlocker.RemoveFromHierarchy();
                done();
            }).StartingIn((long)(seconds * 1000f));
            pendingLeave = timer;
        }

        void CancelLeave()
        {
            leaveCount++;
            pendingLeave?.Pause();
            pendingLeave = null;
            exitBlocker?.RemoveFromHierarchy();
        }

        // made on first use, so a screen that never closes mid-fade never builds one
        VisualElement ExitBlocker
        {
            get
            {
                if (exitBlocker != null) return exitBlocker;
                exitBlocker = new VisualElement { pickingMode = PickingMode.Position };
                exitBlocker.style.position = Position.Absolute;
                exitBlocker.style.left = 0f;
                exitBlocker.style.top = 0f;
                exitBlocker.style.right = 0f;
                exitBlocker.style.bottom = 0f;
                return exitBlocker;
            }
        }

        // each menu item fades and slides in a moment after the one above it; done in code rather than USS
        // because the items' own transitions (colour on focus) would be replaced by any transition list set here
        void StaggerItems()
        {
            FinishStagger();
            Root.Query(className: MenuItemClass).ToList(staggered);
            if (staggered.Count == 0) return;
            // from the screen edge the menus sit against
            float distance = ItemEnterDistance * (MenusOnLeft() ? -1f : 1f);
            // unscaled: the pause menu sets the time scale to 0
            float start = UnityEngine.Time.unscaledTime;
            foreach (var item in staggered) ApplyItemEntry(item, 0f, distance);
            stagger = Root.schedule.Execute(() =>
            {
                float elapsed = UnityEngine.Time.unscaledTime - start;
                bool done = true;
                for (int i = 0; i < staggered.Count; i++)
                {
                    // later items wait their turn, up to a cap so a long list isn't still arriving a second later
                    float delay = UnityEngine.Mathf.Min(i, StaggerMaxSteps) * StaggerSeconds;
                    float progress = UnityEngine.Mathf.Clamp01((elapsed - delay) / ItemEnterSeconds);
                    if (progress < 1f) done = false;
                    ApplyItemEntry(staggered[i], progress, distance);
                }
                if (done) FinishStagger();
            }).Every(0);
        }

        static void ApplyItemEntry(VisualElement item, float progress, float distance)
        {
            // ease-out cubic, the same curve as --ease-out
            float eased = 1f - (1f - progress) * (1f - progress) * (1f - progress);
            item.style.opacity = eased;
            item.style.translate = new Translate(distance * (1f - eased), 0f);
        }

        // also when leaving mid-entry, so no item is left half faded
        void FinishStagger()
        {
            stagger?.Pause();
            stagger = null;
            foreach (var item in staggered)
            {
                item.style.opacity = StyleKeyword.Null;
                item.style.translate = StyleKeyword.Null;
            }
            staggered.Clear();
        }

        bool MenusOnLeft()
        {
            for (var element = Root.hierarchy.parent; element != null; element = element.hierarchy.parent)
            {
                if (element.ClassListContains(UIRoot.MenusLeftClass)) return true;
            }
            return false;
        }

        // stays drawn and enabled under a screen that KeepsScreenBelowShown; only its focus is noted, for when that screen closes
        internal void StayBehind()
        {
            RememberFocus();
            stayedBehind = true;
            Root.AddToClassList(BehindClass);
        }

        // still drawn under the overlay, but disabled: navigation would otherwise walk focus out of the dialog onto this screen's buttons
        internal void CoverWithOverlay()
        {
            RememberFocus();
            if (!Root.enabledSelf) return;
            Root.SetEnabled(false);
            disabledByOverlay = true;
        }

        // remembered so backing out of a sub-screen lands on the button that opened it
        void RememberFocus()
        {
            if (Root.focusController?.focusedElement is VisualElement focused && Root.Contains(focused)) lastFocused = focused;
        }

        internal void NotifyOpened() => OnOpened();

        internal void NotifyClosed()
        {
            // the next open starts at the default, not wherever this visit ended
            lastFocused = null;
            OnClosed();
            Closed?.Invoke();
        }

        // Focus() from code reports no direction, so the sound player can't hear hover as a move; it's sent here instead
        static void Hover(VisualElement item)
        {
            // sliding back onto the row that already has focus isn't a move
            if (item.focusController?.focusedElement == item) return;
            item.Focus();
            UICueEvent.Send(item, UICue.Move);
        }

        void RestoreFocus() => (lastFocused ?? DefaultFocus)?.Focus();

        void OnFocusOut(FocusOutEvent focusEvent)
        {
            // a screen covered by another must not pull focus back into itself
            if (Stack?.Top != this) return;
            // a click on empty space clears focus and leaves the gamepad nothing to navigate from
            if (focusEvent.relatedTarget == null) Root.schedule.Execute(RestoreFocus);
        }
    }
}
