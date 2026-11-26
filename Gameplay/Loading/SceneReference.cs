using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Saga.Gameplay
{
    // a scene picked as an asset instead of typed as a name: renaming or moving the file keeps the link, and its drawer flags a scene missing from the build
    [Serializable]
    public class SceneReference : ISerializationCallbackReceiver
    {
        // typed Object because SceneAsset is editor-only; in a player build this reference is simply empty
        [SerializeField] Object sceneAsset;
        // what a build loads by; rewritten from the asset whenever the owner is serialized, which includes building
        [SerializeField] string scenePath = "";

        public string Path
        {
            get
            {
#if UNITY_EDITOR
                // the asset is the truth in the editor, so a rename since the owner was last saved can't send Play mode to a stale path
                if (sceneAsset != null) return UnityEditor.AssetDatabase.GetAssetPath(sceneAsset);
#endif
                return scenePath;
            }
        }

        // what SceneManager reports as scene.name, for code that compares against a loaded scene
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

        public bool IsSet => !string.IsNullOrEmpty(Path);

        // -1 when it isn't in the build's scene list, where loading it fails
        public int BuildIndex => IsSet ? SceneUtility.GetBuildIndexByScenePath(Path) : -1;

        public void OnBeforeSerialize()
        {
#if UNITY_EDITOR
            try
            {
                scenePath = sceneAsset != null ? UnityEditor.AssetDatabase.GetAssetPath(sceneAsset) : "";
            }
            // serialization can run off the main thread, where AssetDatabase throws; the last good path stays
            catch (UnityException) { }
#endif
        }

        public void OnAfterDeserialize() { }

        public override string ToString() => Path;
    }
}
