using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Saga.Gameplay;
using Saga.Tools.Editor;
using Saga.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Saga.Tests
{
    // the mistakes the validators exist for, built in a throwaway scene, so each check is known to fire and each fix to work
    public class SceneValidatorTests
    {
        Scene scene;

        // replaces the runner's own untitled scene, which can't have another opened beside it while unsaved;
        // the Test Runner saves the scenes that were open before the run and restores them after it
        [SetUp]
        public void SetUp() => scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        static List<ValidationIssue> Validate(Scene scene) => SagaSceneValidator.Validate(scene);

        static ValidationIssue Find(List<ValidationIssue> issues, string fragment) =>
            issues.FirstOrDefault(issue => issue.Message.Contains(fragment));

        [Test]
        public void AnEmptySceneHasNoIssues()
        {
            Assert.IsEmpty(Validate(scene));
        }

        [Test]
        public void MainMenuAndGameUIOnOneObjectIsAnError()
        {
            var ui = new GameObject("UI");
            ui.AddComponent<UIRoot>();
            ui.AddComponent<MainMenuController>();
            ui.AddComponent<PauseController>();
            var issue = Find(Validate(scene), "both the main menu and the game UI");
            Assert.IsNotNull(issue);
            Assert.AreEqual(ValidationSeverity.Error, issue.Severity);
        }

        [Test]
        public void SaveControllerWithoutAPlayerIsReported()
        {
            new GameObject("Save").AddComponent<SaveController>();
            var issues = Validate(scene);
            Assert.IsNotNull(Find(issues, "no player in this scene"));
            Assert.IsNotNull(Find(issues, "no Travel assigned"), "an empty Travel throws the moment the scene starts");
        }

        [Test]
        public void CameraWithPostOffInFrontOfVolumesIsFixed()
        {
            var volume = new GameObject("Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            var camera = new GameObject("Camera").AddComponent<Camera>();
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;

            var issue = Find(Validate(scene), "Post Processing off");
            Assert.IsNotNull(issue);
            Assert.IsNotNull(issue.Fix);
            issue.Fix();
            Assert.IsTrue(data.renderPostProcessing);
            Assert.IsNull(Find(Validate(scene), "Post Processing off"));
        }

        [Test]
        public void InspectablesWithoutAnInspectorGetOneAdded()
        {
            var ui = new GameObject("UI");
            ui.AddComponent<UIRoot>();
            ui.AddComponent<PauseController>();
            new GameObject("Box").AddComponent<Inspectable>();

            var issue = Find(Validate(scene), "no ObjectInspector");
            Assert.IsNotNull(issue);
            issue.Fix();
            Assert.IsNotNull(ui.GetComponent<ObjectInspector>());
        }

        [Test]
        public void TwoAudioListenersAreReported()
        {
            new GameObject("Ears A").AddComponent<AudioListener>();
            new GameObject("Ears B").AddComponent<AudioListener>();
            Assert.IsNotNull(Find(Validate(scene), "2 active AudioListeners"));
        }
    }

    public class MaterialValidatorTests
    {
        string folder;

        [SetUp]
        public void SetUp()
        {
            string guid = AssetDatabase.CreateFolder("Assets", "SagaMaterialValidatorTests");
            folder = AssetDatabase.GUIDToAssetPath(guid);
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(folder);

        Material CreateStandard(string name)
        {
            var shader = Shader.Find("Saga/Standard");
            Assume.That(shader, Is.Not.Null, "Saga/Standard isn't loaded");
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, $"{folder}/{name}.mat");
            return material;
        }

        List<ValidationIssue> Validate() => SagaMaterialValidator.Validate(new[] { folder });

        [Test]
        public void MetalWithRoughnessZeroOverAnOrmMapIsFixed()
        {
            var orm = new Texture2D(4, 4);
            AssetDatabase.CreateAsset(orm, $"{folder}/ORM.asset");
            var material = CreateStandard("Steel");
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Roughness", 0f);
            material.SetTexture("_ORMMap", orm);
            AssetDatabase.SaveAssets();

            var issue = Validate().FirstOrDefault(found => found.Context == material && found.Message.Contains("Roughness 0"));
            Assert.IsNotNull(issue);
            issue.Fix();
            Assert.AreEqual(1f, material.GetFloat("_Roughness"));
        }

        [Test]
        public void RoughMetalIsFine()
        {
            var orm = new Texture2D(4, 4);
            AssetDatabase.CreateAsset(orm, $"{folder}/ORM.asset");
            var material = CreateStandard("Brushed");
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Roughness", 1f);
            material.SetTexture("_ORMMap", orm);
            AssetDatabase.SaveAssets();

            Assert.IsFalse(Validate().Any(found => found.Context == material && found.Message.Contains("Roughness 0")));
        }

        [Test]
        public void PropertiesFromAnotherShaderAreStripped()
        {
            var material = CreateStandard("Migrated");
            // written into the saved properties directly, the way a material switched from another shader carries its old values;
            // SetFloat on a property the shader doesn't have isn't kept
            var serialized = new SerializedObject(material);
            var floats = serialized.FindProperty("m_SavedProperties.m_Floats");
            floats.arraySize++;
            var leftover = floats.GetArrayElementAtIndex(floats.arraySize - 1);
            leftover.FindPropertyRelative("first").stringValue = "_SpecIntensity";
            leftover.FindPropertyRelative("second").floatValue = 14.7f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            var issue = Validate().FirstOrDefault(found => found.Context == material && found.Message.Contains("_SpecIntensity"));
            Assert.IsNotNull(issue);
            issue.Fix();
            Assert.IsFalse(Validate().Any(found => found.Context == material && found.Message.Contains("_SpecIntensity")));
        }
    }
}
