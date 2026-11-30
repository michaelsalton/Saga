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
        protected virtual Focusable DefaultFocus => Root.Q(className: DefaultFocusClass);

        // same moment as OnClosed, for code that composes screens instead of subclassing them
        public event Action Closed;

        Focusable lastFocused;
        // set only when an overlay disabled this screen, so uncovering doesn't re-enable a root its owner disabled on purpose
        bool disabledByOverlay;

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
        public static void RegisterMenuItem(VisualElement item) => item.RegisterCallback<PointerEnterEvent>(_ => Hover(item));

        // return true to consume Back yourself, e.g. to close an open dropdown first
        public virtual bool HandleBack() => false;

        protected void Open(UIScreen screen) => Stack.Push(screen);

        protected void Close() => Stack.Pop();

        // runs when the screen enters the stack, not when backing out of a sub-screen uncovers it
        protected virtual void OnOpened() { }

        // runs when the screen leaves the stack, not when a sub-screen covers it
        protected virtual void OnClosed() { }

        internal void Show()
        {
            if (disabledByOverlay)
            {
                Root.SetEnabled(true);
                disabledByOverlay = false;
            }
            Root.style.display = DisplayStyle.Flex;
            // deferred a tick: an element whose display just changed can't take focus until styles resolve
            Root.schedule.Execute(RestoreFocus);
        }

        internal void Hide()
        {
            RememberFocus();
            Root.style.display = DisplayStyle.None;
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
