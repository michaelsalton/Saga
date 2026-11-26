using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class GameMenuScreen : UIScreen
    {
        readonly MenuTabs tabs;
        readonly InputAction previousTabAction;
        readonly InputAction nextTabAction;
        readonly InputAction scrollAction;
        readonly JournalTab notesTab;
        readonly JournalTab imagesTab;
        // where focus was in each tab, so switching away and back lands on the same item
        readonly Dictionary<MenuTab, Focusable> lastFocusedInTab = new();

        public override bool HidesScene => true;
        protected override Focusable DefaultFocus => FocusTarget(tabs.SelectedTab);

        public GameMenuScreen(VisualTreeAsset template, InputAction previousTabAction, InputAction nextTabAction, InputAction scrollAction) : base(template)
        {
            this.previousTabAction = previousTabAction;
            this.nextTabAction = nextTabAction;
            this.scrollAction = scrollAction;
            tabs = Root.Q<MenuTabs>();
            var notes = Root.Q<MenuTab>("notes");
            var images = Root.Q<MenuTab>("images");
            // a hidden tab's page still ticks, so each one checks it's the tab on screen before reading the stick
            notesTab = new JournalTab(notes, NoteAsset.Kind.Note, scrollAction, () => Stack?.Top == this && tabs.SelectedTab == notes);
            imagesTab = new JournalTab(images, NoteAsset.Kind.Image, scrollAction, () => Stack?.Top == this && tabs.SelectedTab == images);
            Root.Q<Button>("resume").clicked += Close;
            tabs.SelectedIndexChanged += OnSelectedIndexChanged;
            // recorded on every focus instead of at switch time, so it doesn't matter whether hiding a tab drops focus first
            Root.RegisterCallback<FocusInEvent>(OnFocusIn);
            previousTabAction.performed += _ => Step(-1);
            nextTabAction.performed += _ => Step(1);
        }

        protected override void OnOpened()
        {
            previousTabAction.Enable();
            nextTabAction.Enable();
            scrollAction.Enable();
            // before Show schedules focus, so the default-focus entry exists by the time focus looks for it
            notesTab.Fill();
            imagesTab.Fill();
        }

        // the next open starts on the first tab at its default, not wherever this visit ended
        protected override void OnClosed()
        {
            previousTabAction.Disable();
            nextTabAction.Disable();
            scrollAction.Disable();
            tabs.SelectedIndex = 0;
            lastFocusedInTab.Clear();
        }

        void Step(int direction)
        {
            // a sub-screen opened from a tab covers this one; the shoulder buttons aren't ours until it closes
            if (Stack.Top != this || tabs.TabCount == 0) return;
            // wraps, so RB on the last tab lands on the first
            tabs.SelectedIndex = (tabs.SelectedIndex + direction + tabs.TabCount) % tabs.TabCount;
        }

        void OnSelectedIndexChanged(int _)
        {
            // deferred a tick: the tab whose display just changed can't take focus until styles resolve
            Root.schedule.Execute(() => FocusTarget(tabs.SelectedTab)?.Focus());
        }

        void OnFocusIn(FocusInEvent focusEvent)
        {
            if (focusEvent.target is not VisualElement focused) return;
            var tab = focused.GetFirstAncestorOfType<MenuTab>();
            if (tab != null) lastFocusedInTab[tab] = focused;
        }

        Focusable FocusTarget(MenuTab tab)
        {
            if (tab == null) return null;
            return lastFocusedInTab.TryGetValue(tab, out var remembered) ? remembered : tab.Q(className: DefaultFocusClass);
        }
    }
}
