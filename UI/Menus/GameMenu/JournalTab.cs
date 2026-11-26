using System;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // one journal tab: collected entries of one kind down the left, whichever has focus readable on the right
    public class JournalTab
    {
        // on an entry the player hasn't looked at in the menu yet
        const string NewEntryClass = "journal__entry--new";

        readonly NoteAsset.Kind kind;
        readonly VisualElement journal;
        readonly Label emptyLabel;
        readonly ScrollView list;
        readonly Label titleLabel;
        readonly ScrollView page;
        readonly Image picture;
        readonly Label bodyLabel;

        public JournalTab(VisualElement tab, NoteAsset.Kind kind, InputAction scrollAction, Func<bool> isActive)
        {
            this.kind = kind;
            journal = tab.Q(className: "journal");
            emptyLabel = tab.Q<Label>(className: "journal__empty");
            list = tab.Q<ScrollView>(className: "journal__list");
            titleLabel = tab.Q<Label>(className: "journal__title");
            page = tab.Q<ScrollView>(className: "journal__page");
            picture = tab.Q<Image>(className: "journal__image");
            // letterboxes inside the element's box instead of stretching a photo out of proportion
            picture.scaleMode = ScaleMode.ScaleToFit;
            bodyLabel = tab.Q<Label>(className: "journal__body");
            // FocusIn bubbles, so one callback on the list hears every entry
            list.RegisterCallback<FocusInEvent>(OnListFocusIn);
            // focus stays in the list, so the reading pane never sees the gamepad without this
            new StickScroller(page, scrollAction, isActive);
        }

        public void Fill()
        {
            list.Clear();
            NoteAsset first = null;
            foreach (var note in Journal.Collected)
            {
                if (note.EntryKind != kind) continue;
                var entry = new MenuButton { text = string.IsNullOrEmpty(note.Title) ? UIStrings.Get("journal.untitled") : note.Title, userData = note };
                if (first == null)
                {
                    first = note;
                    // GameMenuScreen.FocusTarget looks for this class when the tab has no remembered focus
                    entry.AddToClassList(UIScreen.DefaultFocusClass);
                }
                // always present and shown by a class, so clearing it on focus is a class toggle instead of a tree change
                var newDot = new VisualElement { pickingMode = PickingMode.Ignore };
                newDot.AddToClassList("journal__new-dot");
                entry.Add(newDot);
                entry.EnableInClassList(NewEntryClass, !Journal.IsSeen(note));
                UIScreen.RegisterMenuItem(entry);
                list.Add(entry);
            }
            journal.style.display = first != null ? DisplayStyle.Flex : DisplayStyle.None;
            emptyLabel.style.display = first != null ? DisplayStyle.None : DisplayStyle.Flex;
            // a tab that hasn't been visited yet gets no focus event, and would otherwise show a blank page
            if (first != null) Show(first);
        }

        void OnListFocusIn(FocusInEvent focusEvent)
        {
            if (focusEvent.target is not VisualElement entry || entry.userData is not NoteAsset note) return;
            // a gamepad stepping past the last visible entry would otherwise move focus somewhere off the bottom edge
            list.ScrollTo(entry);
            Show(note);
            // marked here and not in Show: Fill previews the first entry of tabs the player hasn't visited, which isn't looking at it
            Journal.MarkSeen(note);
            entry.RemoveFromClassList(NewEntryClass);
        }

        void Show(NoteAsset note)
        {
            titleLabel.text = note.Title;
            // an untitled scrap shouldn't keep an empty heading's margin above the text
            titleLabel.style.display = string.IsNullOrEmpty(note.Title) ? DisplayStyle.None : DisplayStyle.Flex;
            picture.image = note.Image;
            picture.style.display = note.Image != null ? DisplayStyle.Flex : DisplayStyle.None;
            bodyLabel.text = note.Body;
            // an image-only entry shouldn't leave an empty paragraph's margin under the picture
            bodyLabel.style.display = string.IsNullOrEmpty(note.Body) ? DisplayStyle.None : DisplayStyle.Flex;
            // one page serves every entry, so each one has to start back at the top
            page.scrollOffset = Vector2.zero;
        }
    }
}
