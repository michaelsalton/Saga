using System;
using NUnit.Framework;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace Saga.Tests
{
    // restore-on-register: a system restores the moment it registers, whatever order scene objects wake up in
    public class SaveSystemTests
    {
        class FakeSaveable : ISaveable
        {
            public string SaveKey { get; }
            public string Restored;
            public int RestoreCount;
            public bool ThrowOnRestore;

            public FakeSaveable(string key) => SaveKey = key;

            public string Capture() => "{}";

            public void Restore(string json)
            {
                RestoreCount++;
                if (ThrowOnRestore) throw new InvalidOperationException("bad section");
                Restored = json;
            }
        }

        static SaveGame SaveWith(params (string key, string json)[] sections)
        {
            var save = new SaveGame { sceneName = "Test" };
            foreach (var (key, json) in sections) save.Set(key, json);
            return save;
        }

        [TearDown]
        public void TearDown() => SaveSystem.BeginNew();

        [Test]
        public void RegisteringRestoresItsSection()
        {
            SaveSystem.BeginFromSave(SaveWith(("player", "{\"x\":1}")));
            var player = new FakeSaveable("player");
            SaveSystem.Register(player);
            Assert.AreEqual("{\"x\":1}", player.Restored);
        }

        [Test]
        public void ASectionIsRestoredOnlyOnce()
        {
            SaveSystem.BeginFromSave(SaveWith(("journal", "{}")));
            var journal = new FakeSaveable("journal");
            SaveSystem.Register(journal);
            SaveSystem.Unregister(journal);
            // the same system coming back later in the session, e.g. after a scene change, keeps its live state
            SaveSystem.Register(journal);
            Assert.AreEqual(1, journal.RestoreCount);
        }

        [Test]
        public void KeysNotInTheSaveAreLeftAlone()
        {
            SaveSystem.BeginFromSave(SaveWith(("player", "{}")));
            var glossary = new FakeSaveable("glossary");
            SaveSystem.Register(glossary);
            Assert.AreEqual(0, glossary.RestoreCount, "a save from before the glossary existed has nothing to give it");
        }

        [Test]
        public void ANewGameRestoresNothing()
        {
            SaveSystem.BeginFromSave(SaveWith(("player", "{}")));
            SaveSystem.BeginNew();
            var player = new FakeSaveable("player");
            SaveSystem.Register(player);
            Assert.AreEqual(0, player.RestoreCount);
        }

        [Test]
        public void OneBadSectionDoesNotStopTheRest()
        {
            SaveSystem.BeginFromSave(SaveWith(("broken", "{}"), ("player", "{\"ok\":true}")));
            LogAssert.Expect(LogType.Warning, "[SaveSystem] Restoring 'broken' failed: bad section");
            SaveSystem.Register(new FakeSaveable("broken") { ThrowOnRestore = true });
            var player = new FakeSaveable("player");
            SaveSystem.Register(player);
            Assert.AreEqual("{\"ok\":true}", player.Restored);
        }

        [Test]
        public void SaveGameSetReplacesASection()
        {
            var save = SaveWith(("player", "old"));
            save.Set("player", "new");
            Assert.IsTrue(save.TryGet("player", out string json));
            Assert.AreEqual("new", json);
            Assert.AreEqual(1, save.sections.Count);
        }
    }
}
