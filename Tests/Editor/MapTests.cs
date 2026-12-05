using NUnit.Framework;
using Saga.Gameplay;
using UnityEngine;

namespace Saga.Tests
{
    // the map's discoveries ride across scenes and saves the way the journal does, and markers land where the world map says they should
    public class MapTests
    {
        [SetUp]
        public void SetUp() => Map.Clear();

        [TearDown]
        public void TearDown() => Map.Clear();

        [Test]
        public void DiscoverCountsOnlyTheFirstFind()
        {
            Assert.IsTrue(Map.Discover("tower"));
            Assert.IsFalse(Map.Discover("tower"), "revisiting a place isn't a new discovery");
            Assert.IsFalse(Map.Discover(null));
            Assert.IsFalse(Map.Discover(""));
            Assert.IsTrue(Map.IsDiscovered("tower"));
            Assert.IsFalse(Map.IsDiscovered("well"));
        }

        [Test]
        public void SaveableRoundTripsDiscoveries()
        {
            var host = new GameObject("Map Saveable");
            try
            {
                var saveable = host.AddComponent<MapSaveable>();
                Map.Discover("tower");
                Map.Discover("well");
                string json = saveable.Capture();

                Map.Clear();
                Map.Discover("from another run");
                saveable.Restore(json);

                Assert.IsTrue(Map.IsDiscovered("tower"));
                Assert.IsTrue(Map.IsDiscovered("well"));
                Assert.IsFalse(Map.IsDiscovered("from another run"), "loading replaces the session's discoveries");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WorldPositionsMapOntoTheImage()
        {
            // the asset's defaults cover -500..500 on X and Z
            var map = ScriptableObject.CreateInstance<WorldMap>();
            try
            {
                Assert.AreEqual(new Vector2(0.5f, 0.5f), map.ToMap(new Vector3(0f, 30f, 0f)), "height doesn't matter");
                Assert.AreEqual(new Vector2(0f, 1f), map.ToMap(new Vector3(-500f, 0f, 500f)), "north-west is the image's top-left");
                Assert.IsTrue(WorldMap.IsOnMap(map.ToMap(new Vector3(499f, 0f, -499f))));
                Assert.IsFalse(WorldMap.IsOnMap(map.ToMap(new Vector3(501f, 0f, 0f))));
            }
            finally
            {
                Object.DestroyImmediate(map);
            }
        }
    }
}
