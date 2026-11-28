using System;
using System.IO;
using Saga.Gameplay;
using Saga.Rendering;
using Saga.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Saga.Tools.Editor
{
    // builds a playable scene from the package's prefabs and settings, mirroring the Demo scene's setup without any of its sample content
    public static class SagaSceneCreator
    {
        const string SettingsFolder = "Packages/com.saltbox.saga/Settings";

        [MenuItem("Saga/Create Scene...")]
        public static void CreateScene()
        {
            // checked before anything else, so a missing prefab doesn't leave a half-built scene behind
            var gameUIPrefab = SagaPrefabs.Load(SagaPrefabs.GameUIPath);
            if (gameUIPrefab == null) return;
            var playerPrefab = SagaPrefabs.Load(SagaPrefabs.PlayerPath);
            if (playerPrefab == null) return;

            // false when the save prompt is cancelled
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string activePath = SceneManager.GetActiveScene().path;
            // start the dialog next to the current scene, unless that's untitled or inside the package
            string startFolder = activePath.StartsWith("Assets/")
                ? Path.GetDirectoryName(activePath).Replace('\\', '/')
                : "Assets";

            // empty string means the dialog was cancelled
            string newPath = EditorUtility.SaveFilePanelInProject("Create Saga Scene", "NewScene", "unity", "Name the new scene", startFolder);
            if (string.IsNullOrEmpty(newPath)) return;

            // empty rather than default: the default camera and light would duplicate the ones built below
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SagaPrefabs.Instantiate(gameUIPrefab, null);
            var player = SagaPrefabs.Instantiate(playerPrefab, null);

            var camera = BuildCamera(player);
            BuildDisplaySettings(camera);
            BuildSky();
            new GameObject("Wind").AddComponent<SagaWind>();
            BuildVolume();
            BuildSaveController(player);
            BuildGround();

            // a new scene starts on Unity's default lighting asset; Saga's is the one the time of day and GI are tuned against
            Lightmapping.lightingSettings = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsFolder + "/SagaLighting.lighting");

            // SaveScene overwrites, and the dialog already confirmed that
            EditorSceneManager.SaveScene(scene, newPath);
        }

        static Camera BuildCamera(GameObject player)
        {
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            // close enough that walls and held objects don't clip in first person
            camera.nearClipPlane = 0.05f;
            cameraObject.AddComponent<AudioListener>();

            // the mode controller looks these up on its own GameObject and enables whichever the mode needs, so they start off
            cameraObject.AddComponent<DebugFlyCamera>().enabled = false;
            cameraObject.AddComponent<IsometricCamera>().enabled = false;
            var modeController = cameraObject.AddComponent<CameraModeController>();
            Configure(modeController, serialized =>
            {
                serialized.FindProperty("defaultMode").enumValueIndex = (int)CameraMode.FirstPerson;
                serialized.FindProperty("firstPersonLook").objectReferenceValue = player.GetComponentInChildren<FirstPersonLook>(true);
            });
            return camera;
        }

        static void BuildDisplaySettings(Camera camera)
        {
            var displaySettings = new GameObject("Display Settings").AddComponent<SagaDisplaySettings>();
            // the component's own defaults turn the pixel-art look on; a new scene starts on the plain full-resolution image, as the Demo does
            Configure(displaySettings, serialized =>
            {
                serialized.FindProperty("worldCamera").objectReferenceValue = camera;
                serialized.FindProperty("pixelMode").boolValue = false;
                serialized.FindProperty("quantize").boolValue = false;
                serialized.FindProperty("dither").boolValue = false;
            });
        }

        static void BuildSky()
        {
            var skyObject = new GameObject("Sky");
            skyObject.transform.rotation = Quaternion.Euler(50f, -50f, 0f);

            var sun = skyObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.useColorTemperature = true;
            sun.colorTemperature = 4500f;
            // the Lighting window's Sun Source, as in the Demo; the sky itself follows _SagaSunDirection, which the time of day sets
            RenderSettings.sun = sun;
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(SettingsFolder + "/SagaSky.mat");

            // re-captured by the time of day each time the sun steps, so reflections follow the sky's colour
            var probe = new GameObject("Reflection Probe").AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.resolution = 128;

            var timeOfDay = skyObject.AddComponent<SagaTimeOfDay>();
            Configure(timeOfDay, serialized =>
            {
                serialized.FindProperty("profile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SagaTimeOfDayProfile>(SettingsFolder + "/SagaTimeOfDayProfile.asset");
                serialized.FindProperty("sunLight").objectReferenceValue = sun;
                serialized.FindProperty("reflectionProbe").objectReferenceValue = probe;
                serialized.FindProperty("hour").floatValue = 16f;
            });
        }

        static void BuildVolume()
        {
            // global so post-processing and Saga's volume overrides apply wherever the camera goes
            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SettingsFolder + "/SagaVolumeProfile.asset");
        }

        static void BuildSaveController(GameObject player)
        {
            var saveObject = new GameObject("SaveController");
            // these hold scene references, which the player prefab can't carry, so they're wired here instead
            Configure(saveObject.AddComponent<SaveController>(), serialized =>
                serialized.FindProperty("travel").objectReferenceValue = player.GetComponentInChildren<PlayerTravel>(true));
            Configure(saveObject.AddComponent<PlayerSaveable>(), serialized =>
                serialized.FindProperty("player").objectReferenceValue = player.GetComponentInChildren<PlayerMotor>(true));
            // left without a note catalog: that's game content, and the component warns about it on the first save that holds a note
            saveObject.AddComponent<JournalSaveable>();
        }

        static void BuildGround()
        {
            // something to stand on, so the player doesn't fall out of the world on the first play; it takes the pipeline's default material
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(10f, 1f, 10f);
        }

        // the fields are private and serialized, so they're set the way the Inspector sets them
        static void Configure(Object component, Action<SerializedObject> edit)
        {
            var serialized = new SerializedObject(component);
            edit(serialized);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
