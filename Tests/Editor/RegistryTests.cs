using NUnit.Framework;
using Saga.Gameplay;
using UnityEngine;

namespace Saga.Tests
{
    // Journal and Glossary are the static registries the game menu and saves read; first pickup, repeats and seen marks are what the menu shows
    public class RegistryTests
    {
        NoteAsset note;
        NoteAsset otherNote;
        GlossaryEntry entry;

        [SetUp]
        public void SetUp()
        {
            Journal.Clear();
            Glossary.Clear();
            note = ScriptableObject.CreateInstance<NoteAsset>();
            otherNote = ScriptableObject.CreateInstance<NoteAsset>();
            entry = ScriptableObject.CreateInstance<GlossaryEntry>();
        }

        [TearDown]
        public void TearDown()
        {
            Journal.Clear();
            Glossary.Clear();
            Object.DestroyImmediate(note);
            Object.DestroyImmediate(otherNote);
            Object.DestroyImmediate(entry);
        }

        [Test]
        public void JournalAddsOnceAndKeepsPickupOrder()
        {
            Assert.IsTrue(Journal.Add(otherNote));
            Assert.IsTrue(Journal.Add(note));
            Assert.IsFalse(Journal.Add(note), "a second pickup of the same note isn't a new entry");
            Assert.IsFalse(Journal.Add(null));
            CollectionAssert.AreEqual(new[] { otherNote, note }, Journal.Collected);
        }

        [Test]
        public void JournalSeenIsSeparateFromCollected()
        {
            Journal.Add(note);
            Assert.IsFalse(Journal.IsSeen(note));
            Journal.MarkSeen(note);
            Assert.IsTrue(Journal.IsSeen(note));
            Journal.Clear();
            Assert.IsFalse(Journal.Contains(note));
            Assert.IsFalse(Journal.IsSeen(note), "a new game forgets what was read too");
        }

        [Test]
        public void GlossaryUnlocksOnce()
        {
            Assert.IsTrue(Glossary.Unlock(entry));
            Assert.IsFalse(Glossary.Unlock(entry));
            Assert.IsFalse(Glossary.Unlock(null));
            Assert.IsTrue(Glossary.Contains(entry));
            Assert.AreEqual(1, Glossary.Unlocked.Count);
        }

        [Test]
        public void GlossarySeenAndClear()
        {
            Glossary.Unlock(entry);
            Glossary.MarkSeen(entry);
            Assert.IsTrue(Glossary.IsSeen(entry));
            Glossary.Clear();
            Assert.IsFalse(Glossary.Contains(entry));
            Assert.IsFalse(Glossary.IsSeen(entry));
        }

        [Test]
        public void NotesAndEntriesShareTheMenuEntryShape()
        {
            IMenuEntry asMenuEntry = note;
            Assert.AreEqual(1, asMenuEntry.Category, "a new note starts in the first category");
            Assert.IsFalse(((IMenuEntry)entry).LargeImage, "glossary pictures are illustrations, not photos");
            Assert.IsNotNull(note.GlossaryEntries);
        }
    }
}
