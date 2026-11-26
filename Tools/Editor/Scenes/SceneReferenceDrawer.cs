using System.Linq;
using Saga.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Saga.Tools.Editor
{
    [CustomPropertyDrawer(typeof(SceneReference))]
    public class SceneReferenceDrawer : PropertyDrawer
    {
        const float ButtonWidth = 110f;

        enum BuildState { NotSet, InBuild, Disabled, Missing }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float line = EditorGUIUtility.singleLineHeight;
            // a second row only when there's something wrong to say
            return State(property) is BuildState.Disabled or BuildState.Missing ? line * 2f + EditorGUIUtility.standardVerticalSpacing : line;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var assetProperty = property.FindPropertyRelative("sceneAsset");
            var pathProperty = property.FindPropertyRelative("scenePath");
            EditorGUI.BeginProperty(position, label, property);

            var fieldRect = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.BeginChangeCheck();
            var picked = EditorGUI.ObjectField(fieldRect, label, assetProperty.objectReferenceValue, typeof(SceneAsset), false);
            if (EditorGUI.EndChangeCheck())
            {
                assetProperty.objectReferenceValue = picked;
                // written now as well as on serialize, so the path is right even before the owner is next saved
                pathProperty.stringValue = picked != null ? AssetDatabase.GetAssetPath(picked) : "";
            }

            var state = State(property);
            if (state is BuildState.Disabled or BuildState.Missing)
            {
                float rowY = fieldRect.yMax + EditorGUIUtility.standardVerticalSpacing;
                var messageRect = new Rect(position.x + EditorGUIUtility.labelWidth, rowY, position.width - EditorGUIUtility.labelWidth - ButtonWidth - 4f, EditorGUIUtility.singleLineHeight);
                var buttonRect = new Rect(position.xMax - ButtonWidth, rowY, ButtonWidth, EditorGUIUtility.singleLineHeight);
                string message = state == BuildState.Missing ? "Not in the build's scene list" : "Disabled in the build's scene list";
                EditorGUI.LabelField(messageRect, new GUIContent(message, EditorGUIUtility.IconContent("console.warnicon.sml").image));
                if (GUI.Button(buttonRect, state == BuildState.Missing ? "Add to Build" : "Enable")) AddToBuild(AssetDatabase.GetAssetPath(assetProperty.objectReferenceValue));
            }

            EditorGUI.EndProperty();
        }

        static BuildState State(SerializedProperty property)
        {
            var asset = property.FindPropertyRelative("sceneAsset").objectReferenceValue;
            if (asset == null) return BuildState.NotSet;
            string path = AssetDatabase.GetAssetPath(asset);
            // the editor's scene list; unverified whether an active Build Profile with its own scene list is reflected here
            var entry = EditorBuildSettings.scenes.FirstOrDefault(scene => scene.path == path);
            if (entry == null) return BuildState.Missing;
            return entry.enabled ? BuildState.InBuild : BuildState.Disabled;
        }

        static void AddToBuild(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            int index = scenes.FindIndex(scene => scene.path == path);
            // a disabled entry is enabled in place, so its position in the list (and its build index) doesn't move
            if (index >= 0) scenes[index] = new EditorBuildSettingsScene(path, true);
            else scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
