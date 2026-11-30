using NUnit.Framework;
using Saga.UI;
using UnityEditor;
using UnityEngine;

namespace Saga.Tests
{
    // the CSV reader is hand-written character by character; these are the sheets Excel actually produces
    public class CreditsTests
    {
        Credits credits;

        [SetUp]
        public void SetUp() => credits = ScriptableObject.CreateInstance<Credits>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(credits);

        void Load(string csv)
        {
            // the source field is private, as the Inspector sets it; SerializedObject reaches it the same way
            var serialized = new SerializedObject(credits);
            serialized.FindProperty("source").objectReferenceValue = new TextAsset(csv);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test]
        public void HeaderRowIsSkippedAndBlankSectionContinuesTheOneAbove()
        {
            Load("Section,Name\nDirector,Ann\n,Bob\nArt,Cy\n");
            var sections = credits.Sections;
            Assert.AreEqual(2, sections.Count);
            Assert.AreEqual("Director", sections[0].heading);
            CollectionAssert.AreEqual(new[] { "Ann", "Bob" }, sections[0].names);
            Assert.AreEqual("Art", sections[1].heading);
            CollectionAssert.AreEqual(new[] { "Cy" }, sections[1].names);
        }

        [Test]
        public void QuotedCommaStaysInOneName()
        {
            Load("Section,Name\nThanks,\"Smith, Jr.\"\n");
            CollectionAssert.AreEqual(new[] { "Smith, Jr." }, credits.Sections[0].names);
        }

        [Test]
        public void DoubledQuoteInsideQuotesIsOneQuote()
        {
            Load("Section,Name\nThanks,\"Say \"\"hi\"\"\"\n");
            CollectionAssert.AreEqual(new[] { "Say \"hi\"" }, credits.Sections[0].names);
        }

        [Test]
        public void WindowsLineEndingsAndNoTrailingNewline()
        {
            Load("Section,Name\r\nA,x\r\nB,y");
            var sections = credits.Sections;
            Assert.AreEqual(2, sections.Count);
            CollectionAssert.AreEqual(new[] { "x" }, sections[0].names);
            CollectionAssert.AreEqual(new[] { "y" }, sections[1].names);
        }

        [Test]
        public void ByteOrderMarkDoesNotBreakTheHeader()
        {
            Load("﻿Section,Name\nA,x\n");
            Assert.AreEqual(1, credits.Sections.Count);
            Assert.AreEqual("A", credits.Sections[0].heading);
        }

        [Test]
        public void HeadingRowWithNoNameStartsTheSectionForTheRowsBelow()
        {
            Load("Section,Name\nCast,\n,Dee\n,Eve\n");
            Assert.AreEqual(1, credits.Sections.Count);
            CollectionAssert.AreEqual(new[] { "Dee", "Eve" }, credits.Sections[0].names);
        }

        [Test]
        public void CellsAreTrimmed()
        {
            Load("Section,Name\n  Music  ,  Fay  \n");
            Assert.AreEqual("Music", credits.Sections[0].heading);
            CollectionAssert.AreEqual(new[] { "Fay" }, credits.Sections[0].names);
        }
    }
}
