using System;
using System.Collections.Generic;
using System.Globalization;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // one list tab of the game menu (the Journal, the Glossary), in three columns: entries down the left under collapsible category headers,
    // the clicked one's picture in the middle, and its title and text on the right
    public class JournalTab
    {
        // where a tab's entries come from and where it records that one has been read
        public class Source
        {
            public Func<IEnumerable<IMenuEntry>> Entries;
            // null treats every entry as found; set, the rest list as "???" lines that can't be picked
            public Func<IMenuEntry, bool> IsFound;
            public Func<IMenuEntry, bool> IsSeen;
            public Action<IMenuEntry> MarkSeen;
        }

        // on an entry the player hasn't looked at in the menu yet, and on a category header holding one
        const string NewEntryClass = "journal__entry--new";
        const string CategoryClass = "journal__category";
        const string CategoryExpandedClass = "journal__category--expanded";
        const string CategoryItemsClass = "journal__category-items";
        // on the entry the reader is showing, so it stays marked while focus moves on
        const string SelectedEntryClass = "journal__entry--selected";
        const string EntryClass = "journal__entry";
        // on the journal while an image is showing, which fills the middle column instead of sitting in it like an illustration
        const string ImageEntryClass = "journal--images";
        const string UnknownName = "???";

        readonly Source source;
        readonly VisualElement tab;
        // header names, top to bottom; empty lists every entry flat, without headers
        readonly IReadOnlyList<string> categories;
        // indices the player folded; outlives Fill, so the journal reopens the way they left it
        readonly HashSet<int> collapsed = new();
        // what the reader shows; outlives Fill like collapsed, and null until the player clicks something
        IMenuEntry selected;
        MenuButton selectedEntry;
        // for the read / listed count over the list
        int listedCount;
        int seenCount;
        readonly VisualElement journal;
        readonly Label emptyLabel;
        readonly ScrollView list;
        readonly Label headingLabel;
        readonly Label countLabel;
        readonly Image picture;
        readonly Label titleLabel;
        readonly Label subtitleLabel;
        readonly ScrollView page;
        readonly Label bodyLabel;
        readonly Label placeholderLabel;

        public JournalTab(VisualElement tab, Source source, IReadOnlyList<string> categories, InputAction scrollAction, Func<bool> isActive)
        {
            this.tab = tab;
            this.source = source;
            this.categories = categories ?? Array.Empty<string>();
            journal = tab.Q(className: "journal");
            emptyLabel = tab.Q<Label>(className: "journal__empty");
            list = tab.Q<ScrollView>(className: "journal__list");
            headingLabel = tab.Q<Label>(className: "journal__heading");
            countLabel = tab.Q<Label>(className: "journal__count");
            picture = tab.Q<Image>(className: "journal__image");
            // letterboxes inside the element's box instead of stretching a photo out of proportion
            picture.scaleMode = ScaleMode.ScaleToFit;
            titleLabel = tab.Q<Label>(className: "journal__title");
            subtitleLabel = tab.Q<Label>(className: "journal__subtitle");
            page = tab.Q<ScrollView>(className: "journal__page");
            bodyLabel = tab.Q<Label>(className: "journal__body");
            placeholderLabel = tab.Q<Label>(className: "journal__placeholder");
            // FocusIn bubbles, so one callback on the list hears every entry
            list.RegisterCallback<FocusInEvent>(OnListFocusIn);
            // focus stays in the list, so the reading pane never sees the gamepad without this
            new StickScroller(page, scrollAction, isActive);
        }

        static string Upper(string text) => text?.ToUpper(CultureInfo.CurrentCulture);

        public void Fill()
        {
            list.Clear();
            // rebuilt below if the selected entry is still listed
            selectedEntry = null;
            listedCount = 0;
            seenCount = 0;

            // bucketed first so each header knows its count, and empty categories never get a header
            var groups = new List<IMenuEntry>[Math.Max(1, categories.Count)];
            for (int i = 0; i < groups.Length; i++) groups[i] = new List<IMenuEntry>();
            foreach (var item in source.Entries())
            {
                if (item == null) continue;
                groups[GroupOf(item)].Add(item);
                // the count over the list stays read / collected; placeholders aren't in it
                if (!IsFound(item)) continue;
                listedCount++;
                if (source.IsSeen(item)) seenCount++;
            }

            IMenuEntry first = null;
            VisualElement firstHeader = null;
            VisualElement firstVisibleEntry = null;
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i].Count == 0) continue;
                first ??= groups[i][0];

                VisualElement container = list;
                bool expanded = true;
                if (categories.Count > 0)
                {
                    expanded = !collapsed.Contains(i);
                    var header = AddCategory(i, groups[i], expanded, out container);
                    firstHeader ??= header;
                }

                foreach (var item in groups[i])
                {
                    if (!IsFound(item))
                    {
                        AddUnknown(container);
                        continue;
                    }
                    var entry = AddEntry(item, container);
                    if (expanded) firstVisibleEntry ??= entry;
                }
            }

            // the tab's own name heads the list; the localized label has arrived by the time the menu opens
            if (headingLabel != null) headingLabel.text = Upper((tab as MenuTab)?.Label) + ":";
            UpdateCount();
            // GameMenuScreen.FocusTarget looks for this class when the tab has no remembered focus; a header when everything is folded
            (firstVisibleEntry ?? firstHeader)?.AddToClassList(UIScreen.DefaultFocusClass);
            journal.style.display = first != null ? DisplayStyle.Flex : DisplayStyle.None;
            emptyLabel.style.display = first != null ? DisplayStyle.None : DisplayStyle.Flex;
            // AddEntry found the selected entry's new button; without one it left the list (e.g. a new game), so the reader starts over
            if (selectedEntry == null) selected = null;
            Show(selected);
        }

        void UpdateCount()
        {
            if (countLabel != null) countLabel.text = $"{seenCount}/{listedCount}";
        }

        // a Category past the end, e.g. after the list was shortened, lands in the last group instead of vanishing
        int GroupOf(IMenuEntry item) => categories.Count == 0 ? 0 : Mathf.Clamp(item.Category - 1, 0, categories.Count - 1);

        bool IsFound(IMenuEntry item) => source.IsFound == null || source.IsFound(item);

        string CategoryName(IMenuEntry item) => categories.Count == 0 ? null : categories[GroupOf(item)];

        MenuButton AddCategory(int index, List<IMenuEntry> items, bool expanded, out VisualElement group)
        {
            int foundCount = items.FindAll(IsFound).Count;
            // found / total like the map's count; a tab without placeholders keeps the plain count
            string count = foundCount == items.Count ? $"{items.Count}" : $"{foundCount}/{items.Count}";
            var header = new MenuButton { text = $"{Upper(categories[index])} ({count})" };
            header.AddToClassList(CategoryClass);
            header.EnableInClassList(CategoryExpandedClass, expanded);
            var chevron = new VisualElement { pickingMode = PickingMode.Ignore };
            chevron.AddToClassList("journal__chevron");
            header.Add(chevron);
            AddNewMark(header);
            // a folded group still says it has something unread
            // a placeholder has never been seen, so without the found check the mark would never clear
            header.EnableInClassList(NewEntryClass, items.Exists(item => IsFound(item) && !source.IsSeen(item)));
            UIScreen.RegisterMenuItem(header);
            list.Add(header);

            // the header lives outside its items, so a query for unread entries under the items never finds the header itself
            var container = new VisualElement { userData = header };
            container.AddToClassList(CategoryItemsClass);
            container.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            list.Add(container);

            header.clicked += () =>
            {
                // Remove only succeeds when the group was folded, so it doubles as the toggle
                bool nowExpanded = collapsed.Remove(index);
                if (!nowExpanded) collapsed.Add(index);
                header.EnableInClassList(CategoryExpandedClass, nowExpanded);
                container.style.display = nowExpanded ? DisplayStyle.Flex : DisplayStyle.None;
            };
            group = container;
            return header;
        }

        MenuButton AddEntry(IMenuEntry item, VisualElement container)
        {
            var entry = new MenuButton { text = Upper(string.IsNullOrEmpty(item.Title) ? UIStrings.Get("journal.untitled") : item.Title), userData = item };
            // a plain line of text, styled from scratch in GameMenu.uss instead of fighting the shared text-button and default button looks
            entry.RemoveFromClassList(MenuButton.UssClassName);
            entry.RemoveFromClassList(Button.ussClassName);
            entry.AddToClassList(EntryClass);
            // the right-pointing arrow beside the open entry: a square turned 45 degrees, half of it clipped away
            var marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.AddToClassList("journal__marker");
            var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("journal__marker-arrow");
            marker.Add(arrow);
            entry.Add(marker);
            AddNewMark(entry);
            entry.EnableInClassList(NewEntryClass, !source.IsSeen(item));
            if (item == selected)
            {
                selectedEntry = entry;
                entry.AddToClassList(SelectedEntryClass);
            }
            // hover and stick navigation only move focus; a click or submit is what opens an entry
            entry.clicked += () => Select(item, entry);
            UIScreen.RegisterMenuItem(entry);
            container.Add(entry);
            return entry;
        }

        // an entry not found yet: a greyed "???" line holding its slot; the arrow and "!" are absolute, so leaving them out shifts nothing
        void AddUnknown(VisualElement container)
        {
            var entry = new MenuButton { text = UnknownName };
            entry.RemoveFromClassList(MenuButton.UssClassName);
            entry.RemoveFromClassList(Button.ussClassName);
            entry.AddToClassList(EntryClass);
            // greyed by .journal__entry:disabled, the rule the map's placeholders use, and skipped by stick navigation
            entry.SetEnabled(false);
            entry.focusable = false;
            container.Add(entry);
        }

        // the "!" in the left gutter; always present and shown by a class, so clearing it is a class toggle instead of a tree change
        static void AddNewMark(VisualElement item)
        {
            var newMark = new Label("!") { pickingMode = PickingMode.Ignore };
            newMark.AddToClassList("journal__new-mark");
            item.Add(newMark);
        }

        void OnListFocusIn(FocusInEvent focusEvent)
        {
            // a gamepad stepping past the last visible entry would otherwise move focus somewhere off the bottom edge
            if (focusEvent.target is VisualElement item) list.ScrollTo(item);
        }

        void Select(IMenuEntry item, MenuButton entry)
        {
            selectedEntry?.RemoveFromClassList(SelectedEntryClass);
            selected = item;
            selectedEntry = entry;
            entry.AddToClassList(SelectedEntryClass);
            Show(item);
            if (!source.IsSeen(item)) seenCount++;
            source.MarkSeen(item);
            UpdateCount();
            entry.RemoveFromClassList(NewEntryClass);
            // the header's mark goes once nothing under it is unread
            if (entry.parent is { userData: MenuButton header } group)
                header.EnableInClassList(NewEntryClass, group.Q(className: NewEntryClass) != null);
        }

        // null shows the prompt to pick an entry instead of a page
        void Show(IMenuEntry item)
        {
            placeholderLabel.style.display = item == null ? DisplayStyle.Flex : DisplayStyle.None;
            page.style.display = item == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (item == null)
            {
                titleLabel.style.display = DisplayStyle.None;
                SetDisplay(subtitleLabel, false);
                picture.style.display = DisplayStyle.None;
                journal.RemoveFromClassList(ImageEntryClass);
                return;
            }

            titleLabel.text = Upper(item.Title);
            // an untitled scrap shouldn't keep an empty heading's rule above the text
            titleLabel.style.display = string.IsNullOrEmpty(item.Title) ? DisplayStyle.None : DisplayStyle.Flex;
            string category = Upper(CategoryName(item));
            if (subtitleLabel != null) subtitleLabel.text = category;
            SetDisplay(subtitleLabel, !string.IsNullOrEmpty(category));

            // the middle column: the entry's picture, or nothing
            picture.image = item.Image;
            picture.style.display = item.Image != null ? DisplayStyle.Flex : DisplayStyle.None;
            journal.EnableInClassList(ImageEntryClass, item.LargeImage);

            bodyLabel.text = item.Body;
            // an image-only entry shouldn't leave an empty paragraph under the title
            bodyLabel.style.display = string.IsNullOrEmpty(item.Body) ? DisplayStyle.None : DisplayStyle.Flex;
            // one page serves every entry, so each one has to start back at the top
            page.scrollOffset = Vector2.zero;
        }

        static void SetDisplay(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
