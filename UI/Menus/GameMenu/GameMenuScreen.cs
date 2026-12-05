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
        readonly JournalTab journalTab;
        readonly JournalTab glossaryTab;
        // null when the game has no world map, and then the tab is gone too
        readonly MapTab mapTab;
        // where focus was in each tab, so switching away and back lands on the same item
        readonly Dictionary<MenuTab, Focusable> lastFocusedInTab = new();

        public override bool HidesScene => true;
        protected override Focusable DefaultFocus => FocusTarget(tabs.SelectedTab);

        public GameMenuScreen(VisualTreeAsset template, InputAction previousTabAction, InputAction nextTabAction, InputAction scrollAction, IReadOnlyList<string> journalCategories, IReadOnlyList<string> glossaryCategories, NoteCatalog noteCatalog, GlossaryCatalog glossaryCatalog, WorldMap worldMap) : base(template)
        {
            this.previousTabAction = previousTabAction;
            this.nextTabAction = nextTabAction;
            this.scrollAction = scrollAction;
            tabs = Root.Q<MenuTabs>();
            var journal = Root.Q<MenuTab>("journal");
            var glossary = Root.Q<MenuTab>("glossary");
            var map = Root.Q<MenuTab>("map");
            // before the menu reaches a panel, so MenuTabs never builds a header for it
            if (worldMap == null || worldMap.Image == null) map.RemoveFromHierarchy();
            else mapTab = new MapTab(map, worldMap, () => Stack?.Top == this && tabs.SelectedTab == map);
            var notes = new JournalTab.Source
            {
                // the whole catalog, so notes not picked up yet still hold their slot as "???"
                Entries = () => noteCatalog != null ? noteCatalog.Notes : Journal.Collected,
                IsFound = entry => Journal.Contains((NoteAsset)entry),
                IsSeen = entry => Journal.IsSeen((NoteAsset)entry),
                MarkSeen = entry => Journal.MarkSeen((NoteAsset)entry),
            };
            var terms = new JournalTab.Source
            {
                // the whole catalog, so entries not unlocked yet still hold their slot as "???"
                Entries = () => glossaryCatalog != null ? glossaryCatalog.Entries : Glossary.Unlocked,
                IsFound = entry => Glossary.Contains((GlossaryEntry)entry),
                IsSeen = entry => Glossary.IsSeen((GlossaryEntry)entry),
                MarkSeen = entry => Glossary.MarkSeen((GlossaryEntry)entry),
            };
            // a hidden tab's page still ticks, so each one checks it's the tab on screen before reading the stick
            journalTab = new JournalTab(journal, notes, journalCategories, scrollAction, () => Stack?.Top == this && tabs.SelectedTab == journal);
            glossaryTab = new JournalTab(glossary, terms, glossaryCategories, scrollAction, () => Stack?.Top == this && tabs.SelectedTab == glossary);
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
            journalTab.Fill();
            glossaryTab.Fill();
            mapTab?.Fill();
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
            // a sub-screen opened from a tab covers this one; the shoulder buttons aren't ours until it closes.
            // Stack is null until the first open, and the action can fire before then: other screens enable the UI actions too
            if (Stack?.Top != this || tabs.TabCount == 0) return;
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
