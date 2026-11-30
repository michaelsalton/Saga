using NUnit.Framework;
using Saga.Gameplay;
using Saga.Rendering;
using Saga.World;
using UnityEditor;
using UnityEngine;

namespace Saga.Tests
{
    // the C# side of systems whose other half is a shader: the gust field audio reads, and the setting that drives the colour filter pass
    public class WindAndSettingsTests
    {
        GameObject host;

        [TearDown]
        public void TearDown()
        {
            if (host != null) Object.DestroyImmediate(host);
            ColorVision.Mode = ColorVisionMode.Off;
            ColorVision.Strength = 1f;
        }

        SagaWind CreateWind(float gustiness)
        {
            host = new GameObject("Wind");
            var wind = host.AddComponent<SagaWind>();
            var serialized = new SerializedObject(wind);
            serialized.FindProperty("gustiness").floatValue = gustiness;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return wind;
        }

        [Test]
        public void GustStaysWithinTheRangeGustinessAllows()
        {
            var wind = CreateWind(0.6f);
            // lerp(1, 0, 0.6) in a dead lull, lerp(1, 2, 0.6) at the peak of a gust
            float sum = 0f;
            int count = 0;
            for (int x = 0; x < 40; x++)
            for (int z = 0; z < 40; z++)
            {
                float gust = wind.GustAt(new Vector3(x * 3.7f, 0f, z * 3.7f));
                Assert.That(gust, Is.InRange(0.4f - 1e-4f, 1.6f + 1e-4f));
                sum += gust;
                count++;
            }
            // the shader treats 1 as the average wind, so the field should centre on it
            Assert.That(sum / count, Is.InRange(0.8f, 1.2f));
        }

        [Test]
        public void NoGustinessIsUniformWind()
        {
            var wind = CreateWind(0f);
            Assert.AreEqual(1f, wind.GustAt(new Vector3(12.3f, 0f, -45.6f)), 1e-5f);
            Assert.AreEqual(1f, wind.GustAt(new Vector3(-300f, 0f, 77f)), 1e-5f);
        }

        [Test]
        public void GustVariesAcrossTheField()
        {
            var wind = CreateWind(1f);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 200; i++)
            {
                float gust = wind.GustAt(new Vector3(i * 1.9f, 0f, i * 0.7f));
                min = Mathf.Min(min, gust);
                max = Mathf.Max(max, gust);
            }
            Assert.Greater(max - min, 0.5f, "a gust field that never changes would make the wind ambience a flat drone");
        }

        [Test]
        public void ColorFilterSettingDrivesThePass()
        {
            var settings = new GameSettings();
            settings.ColorFilter = (int)ColorVisionMode.Deuteranopia;
            settings.ColorFilterStrength = 0.5f;
            Assert.AreEqual(ColorVisionMode.Deuteranopia, ColorVision.Mode);
            Assert.AreEqual(0.5f, ColorVision.Strength, 1e-5f);
        }

        [Test]
        public void ColorFilterOutOfRangeIsClamped()
        {
            var settings = new GameSettings();
            settings.ColorFilter = 9;
            Assert.AreEqual(ColorVisionMode.Tritanopia, ColorVision.Mode);
        }
    }
}
