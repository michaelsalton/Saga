using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Saga.Gameplay;
using Saga.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.Tests
{
    // the game menu's list tabs: entries bucketed under category headers, empty categories hidden, unread marked
    public class JournalTabTests
    {
        class FakeEntry : IMenuEntry
        {
            public string Title { get; set; }
            public string Body => "";
            public Texture2D Image => null;
            public Texture2D Icon => null;
            public int Category { get; set; } = 1;
            public bool LargeImage => false;
        }

        readonly List<IMenuEntry> entries = new();
        readonly HashSet<IMenuEntry> seen = new();
        InputAction scrollAction;
        VisualElement tab;
        ScrollView list;

        [SetUp]
        public void SetUp()
        {
            entries.Clear();
            seen.Clear();
            scrollAction = new InputAction("Scroll", InputActionType.Value);
            tab = BuildTab();
            list = tab.Q<ScrollView>(className: "journal__list");
        }

        [TearDown]
        public void TearDown() => scrollAction.Dispose();

        // the same classes GameMenuScreen.uxml gives a list tab, which is all JournalTab looks up
        static VisualElement BuildTab()
        {
            var tab = new VisualElement();
            var journal = WithClass(new VisualElement(), "journal");
            journal.Add(WithClass(new ScrollView(), "journal__list"));
            journal.Add(WithClass(new Image(), "journal__image"));
            var reader = new VisualElement();
            reader.Add(WithClass(new Label(), "journal__placeholder"));
            reader.Add(WithClass(new Label(), "journal__title"));
            var page = WithClass(new ScrollView(), "journal__page");
            page.Add(WithClass(new Label(), "journal__body"));
            reader.Add(page);
            journal.Add(reader);
            tab.Add(journal);
            tab.Add(WithClass(new Label(), "journal__empty"));
            return tab;
        }

        static T WithClass<T>(T element, string className) where T : VisualElement
        {
            element.AddToClassList(className);
            return element;
        }

        JournalTab CreateTab(params string[] categories)
        {
            var source = new JournalTab.Source
            {
                Entries = () => entries,
                IsSeen = entry => seen.Contains(entry),
                MarkSeen = entry => seen.Add(entry),
            };
            return new JournalTab(tab, source, categories, scrollAction, () => false);
        }

        FakeEntry Add(string title, int category = 1)
        {
            var entry = new FakeEntry { Title = title, Category = category };
            entries.Add(entry);
            return entry;
        }

        List<MenuButton> Headers() => list.Query<MenuButton>(className: "journal__category").ToList();

        List<MenuButton> Cards() => list.Query<MenuButton>(className: "journal__entry").ToList();

        [Test]
        public void EntriesGroupUnderTheirCategoriesAndEmptyOnesAreHidden()
        {
            Add("a", 1);
            Add("c1", 3);
            Add("c2", 3);
            CreateTab("A", "B", "C").Fill();

            var headers = Headers();
            CollectionAssert.AreEqual(new[] { "A (1)", "C (2)" }, headers.Select(header => header.text));
            Assert.AreEqual(3, Cards().Count);
        }

        [Test]
        public void ACategoryPastTheEndLandsInTheLast()
        {
            Add("far", 9);
            CreateTab("A", "B").Fill();
            CollectionAssert.AreEqual(new[] { "B (1)" }, Headers().Select(header => header.text));
        }

        [Test]
        public void NoCategoriesListsFlat()
        {
            Add("one", 2);
            Add("two", 5);
            CreateTab().Fill();
            Assert.AreEqual(0, Headers().Count);
            Assert.AreEqual(2, Cards().Count);
        }

        [Test]
        public void UnreadEntriesMarkTheirHeader()
        {
            var read = Add("read", 1);
            Add("unread", 2);
            seen.Add(read);
            CreateTab("A", "B").Fill();

            var headers = Headers();
            Assert.IsFalse(headers[0].ClassListContains("journal__entry--new"), "everything under A is read");
            Assert.IsTrue(headers[1].ClassListContains("journal__entry--new"), "B holds an unread entry");
        }

        [Test]
        public void EmptyTabShowsTheEmptyMessage()
        {
            CreateTab("A").Fill();
            Assert.AreEqual(DisplayStyle.Flex, tab.Q<Label>(className: "journal__empty").style.display.value);
            Assert.AreEqual(DisplayStyle.None, tab.Q(className: "journal").style.display.value);
        }

        [Test]
        public void TheFirstVisibleEntryTakesDefaultFocus()
        {
            Add("first", 2);
            Add("second", 2);
            CreateTab("A", "B").Fill();
            var focused = list.Query(className: UIScreen.DefaultFocusClass).ToList();
            Assert.AreEqual(1, focused.Count);
            // entries are listed in capitals
            Assert.AreEqual("FIRST", ((MenuButton)focused[0]).text);
        }
    }
}
