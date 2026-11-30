using System;
using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // one list tab of the game menu (the Journal, the Glossary): entries down the left, grouped under collapsible category headers, the clicked one readable on the right
    public class JournalTab
    {
        // where a tab's entries come from and where it records that one has been read
        public class Source
        {
            public Func<IEnumerable<IMenuEntry>> Entries;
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
        const string EntryIconClass = "journal__entry-icon";
        // on the journal while an image is showing, which gets a taller picture than a note's illustration
        const string ImageEntryClass = "journal--images";

        readonly Source source;
        // header names, top to bottom; empty lists every entry flat, without headers
        readonly IReadOnlyList<string> categories;
        // indices the player folded; outlives Fill, so the journal reopens the way they left it
        readonly HashSet<int> collapsed = new();
        // what the reader shows; outlives Fill like collapsed, and null until the player clicks something
        IMenuEntry selected;
        MenuButton selectedEntry;
        readonly VisualElement journal;
        readonly Label emptyLabel;
        readonly ScrollView list;
        readonly Label titleLabel;
        readonly ScrollView page;
        readonly Image picture;
        readonly Label bodyLabel;
        readonly Label placeholderLabel;

        public JournalTab(VisualElement tab, Source source, IReadOnlyList<string> categories, InputAction scrollAction, Func<bool> isActive)
        {
            this.source = source;
            this.categories = categories ?? Array.Empty<string>();
            journal = tab.Q(className: "journal");
            emptyLabel = tab.Q<Label>(className: "journal__empty");
            list = tab.Q<ScrollView>(className: "journal__list");
            titleLabel = tab.Q<Label>(className: "journal__title");
            page = tab.Q<ScrollView>(className: "journal__page");
            picture = tab.Q<Image>(className: "journal__image");
            // letterboxes inside the element's box instead of stretching a photo out of proportion
            picture.scaleMode = ScaleMode.ScaleToFit;
            bodyLabel = tab.Q<Label>(className: "journal__body");
            placeholderLabel = tab.Q<Label>(className: "journal__placeholder");
            // FocusIn bubbles, so one callback on the list hears every entry
            list.RegisterCallback<FocusInEvent>(OnListFocusIn);
            // focus stays in the list, so the reading pane never sees the gamepad without this
            new StickScroller(page, scrollAction, isActive);
        }

        public void Fill()
        {
            list.Clear();
            // rebuilt below if the selected entry is still listed
            selectedEntry = null;

            // bucketed first so each header knows its count, and empty categories never get a header
            var groups = new List<IMenuEntry>[Math.Max(1, categories.Count)];
            for (int i = 0; i < groups.Length; i++) groups[i] = new List<IMenuEntry>();
            foreach (var item in source.Entries())
            {
                if (item != null) groups[GroupOf(item)].Add(item);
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
                    var entry = AddEntry(item, container);
                    if (expanded) firstVisibleEntry ??= entry;
                }
            }

            // GameMenuScreen.FocusTarget looks for this class when the tab has no remembered focus; a header when everything is folded
            (firstVisibleEntry ?? firstHeader)?.AddToClassList(UIScreen.DefaultFocusClass);
            journal.style.display = first != null ? DisplayStyle.Flex : DisplayStyle.None;
            emptyLabel.style.display = first != null ? DisplayStyle.None : DisplayStyle.Flex;
            // AddEntry found the selected entry's new button; without one it left the list (e.g. a new game), so the reader starts over
            if (selectedEntry == null) selected = null;
            Show(selected);
        }

        // a Category past the end, e.g. after the list was shortened, lands in the last group instead of vanishing
        int GroupOf(IMenuEntry item) => categories.Count == 0 ? 0 : Mathf.Clamp(item.Category - 1, 0, categories.Count - 1);

        MenuButton AddCategory(int index, List<IMenuEntry> items, bool expanded, out VisualElement group)
        {
            var header = new MenuButton { text = $"{categories[index]} ({items.Count})" };
            header.AddToClassList(CategoryClass);
            header.EnableInClassList(CategoryExpandedClass, expanded);
            var chevron = new VisualElement { pickingMode = PickingMode.Ignore };
            chevron.AddToClassList("journal__chevron");
            header.Add(chevron);
            AddNewDot(header);
            // a folded group still says it has something unread
            header.EnableInClassList(NewEntryClass, items.Exists(item => !source.IsSeen(item)));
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
            var entry = new MenuButton { text = string.IsNullOrEmpty(item.Title) ? UIStrings.Get("journal.untitled") : item.Title, userData = item };
            // a card, styled from scratch in GameMenu.uss instead of fighting the shared text-button and default button looks
            entry.RemoveFromClassList(MenuButton.UssClassName);
            entry.RemoveFromClassList(Button.ussClassName);
            entry.AddToClassList(EntryClass);
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList(EntryIconClass);
            // the default comes from a class so the USS owns the art; an entry's own icon overrides it inline
            icon.AddToClassList(EntryIconClass + DefaultIconModifier(item));
            if (item.Icon != null) icon.style.backgroundImage = item.Icon;
            entry.Add(icon);
            AddNewDot(entry);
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

        static string DefaultIconModifier(IMenuEntry item) => item switch
        {
            NoteAsset { EntryKind: NoteAsset.Kind.Image } => "--image",
            GlossaryEntry => "--term",
            _ => "--note",
        };

        // always present and shown by a class, so clearing it on focus is a class toggle instead of a tree change
        static void AddNewDot(VisualElement item)
        {
            var newDot = new VisualElement { pickingMode = PickingMode.Ignore };
            newDot.AddToClassList("journal__new-dot");
            item.Add(newDot);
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
            source.MarkSeen(item);
            entry.RemoveFromClassList(NewEntryClass);
            // the header's dot goes once nothing under it is unread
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
                journal.RemoveFromClassList(ImageEntryClass);
                return;
            }

            titleLabel.text = item.Title;
            // an untitled scrap shouldn't keep an empty heading's margin above the text
            titleLabel.style.display = string.IsNullOrEmpty(item.Title) ? DisplayStyle.None : DisplayStyle.Flex;
            picture.image = item.Image;
            picture.style.display = item.Image != null ? DisplayStyle.Flex : DisplayStyle.None;
            journal.EnableInClassList(ImageEntryClass, item.LargeImage);
            bodyLabel.text = item.Body;
            // an image-only entry shouldn't leave an empty paragraph's margin under the picture
            bodyLabel.style.display = string.IsNullOrEmpty(item.Body) ? DisplayStyle.None : DisplayStyle.Flex;
            // one page serves every entry, so each one has to start back at the top
            page.scrollOffset = Vector2.zero;
        }
    }
}
