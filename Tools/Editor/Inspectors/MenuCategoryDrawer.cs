using System.Collections.Generic;
using System.Linq;
using Saga.Gameplay;
using Saga.UI;
using UnityEditor;
using UnityEngine;

namespace Saga.Tools.Editor
{
    // a note's or glossary entry's Category as the game menu's names instead of a bare number
    [CustomPropertyDrawer(typeof(MenuCategoryAttribute))]
    class MenuCategoryDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.Integer)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            var names = MenuCategoryNames.Get(((MenuCategoryAttribute)attribute).ListField, out string source);
            label = new GUIContent(label.text, label.tooltip + (source != null ? $"\nNames from {source}." : "\nNo game menu found to read category names from."));
            EditorGUI.BeginProperty(position, label, property);
            int value = Mathf.Max(1, property.intValue);

            if (names.Count == 0)
            {
                // nothing to name it with, or the tab lists flat; the number still matters once categories exist
                EditorGUI.BeginChangeCheck();
                int typed = EditorGUI.IntField(position, label, value);
                if (EditorGUI.EndChangeCheck()) property.intValue = Mathf.Max(1, typed);
            }
            else
            {
                var options = names.Select((name, i) => new GUIContent($"{i + 1}  {name}")).ToList();
                // kept as its own option, so opening the Inspector never quietly rewrites a value that's past the end
                if (value > names.Count) options.Add(new GUIContent($"{value}  (past the end: listed under {names[^1]})"));
                int index = Mathf.Min(value, names.Count + 1) - 1;
                EditorGUI.BeginChangeCheck();
                int picked = EditorGUI.Popup(position, label, index, options.ToArray());
                if (EditorGUI.EndChangeCheck() && picked < names.Count) property.intValue = picked + 1;
            }
            EditorGUI.EndProperty();
        }
    }

    // finds the GameMenuController whose names the drawer shows: the open scene's, else the first prefab that has one
    static class MenuCategoryNames
    {
        static GameMenuController prefabController;
        static bool searchedPrefabs;

        // a prefab added, removed or edited could change which one has the names
        static MenuCategoryNames() => EditorApplication.projectChanged += () => searchedPrefabs = false;

        public static List<string> Get(string listField, out string source)
        {
            // the scene's instance first: it may override the prefab's names, and it's the one in front of the author
            var controller = Object.FindAnyObjectByType<GameMenuController>(FindObjectsInactive.Include);
            source = controller != null ? $"\"{controller.name}\" in the open scene" : null;
            if (controller == null)
            {
                controller = PrefabController();
                source = controller != null ? $"the {controller.transform.root.name} prefab" : null;
            }

            var names = new List<string>();
            var list = controller != null ? new SerializedObject(controller).FindProperty(listField) : null;
            if (list == null || !list.isArray) return names;
            for (int i = 0; i < list.arraySize; i++) names.Add(list.GetArrayElementAtIndex(i).stringValue);
            return names;
        }

        // loads every prefab once per project change, not on every repaint
        static GameMenuController PrefabController()
        {
            if (searchedPrefabs) return prefabController;
            searchedPrefabs = true;
            prefabController = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var found = prefab != null ? prefab.GetComponentInChildren<GameMenuController>(true) : null;
                if (found == null) continue;
                prefabController = found;
                break;
            }
            return prefabController;
        }
    }
}
