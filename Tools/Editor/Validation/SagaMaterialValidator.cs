using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using Object = UnityEngine.Object;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Saga.Tools.Editor
{
    // problems in materials and their textures that only show as a wrong-looking surface: black metal, pink shaders, files that never downloaded
    public static class SagaMaterialValidator
    {
        const string SagaPackageFolder = "Packages/com.saltbox.saga";
        const string StandardShaderName = "Saga/Standard";
        const string ErrorShaderName = "Hidden/InternalErrorShader";
        // the first line of every Git LFS pointer file
        const string LfsPointerHeader = "version https://git-lfs.github.com/spec";
        // binary files a repo is likely to keep in LFS; text assets can't be pointers worth worrying about
        static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".tga", ".psd", ".exr", ".hdr", ".tif", ".tiff", ".bmp",
            ".fbx", ".obj", ".blend", ".wav", ".mp3", ".ogg", ".aif", ".aiff", ".mp4", ".mov", ".bytes", ".ttf", ".otf",
        };
        static readonly string[] SavedPropertyLists = { "m_TexEnvs", "m_Ints", "m_Floats", "m_Colors" };

        // the project's own assets and Saga's; other packages are read-only and not ours to judge
        public static string[] DefaultFolders => new[] { "Assets", SagaPackageFolder };

        public static List<ValidationIssue> Validate(string[] folders)
        {
            var issues = new List<ValidationIssue>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", folders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                // sub-assets inside a model file aren't editable on their own
                if (material == null || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                CheckMaterial(material, path, IsEditable(path), issues);
            }
            CheckLfsPointers(folders, issues);
            return issues;
        }

        static void CheckMaterial(Material material, string path, bool editable, List<ValidationIssue> issues)
        {
            var shader = material.shader;
            if (shader == null || shader.name == ErrorShaderName)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = $"\"{material.name}\" has no working shader, so it draws pink. Its shader was deleted, renamed or failed to compile.",
                    Context = material,
                });
                // every other check reads the shader's properties
                return;
            }

            if (shader.name == StandardShaderName) CheckStandard(material, editable, issues);
            CheckMissingTextures(material, path, issues);
            CheckLeftovers(material, shader, editable, issues);
        }

        // roughness is the ORM map's green channel times _Roughness, so a 0 multiplier turns any painted roughness into a mirror
        static void CheckStandard(Material material, bool editable, List<ValidationIssue> issues)
        {
            if (material.GetFloat("_Metallic") <= 0f || material.GetFloat("_Roughness") > 0f || material.GetTexture("_ORMMap") == null) return;
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Message = $"\"{material.name}\" is metallic with Roughness 0, which multiplies its ORM map's roughness away. It renders as a perfect mirror, and black wherever there's nothing bright to reflect.",
                Context = material,
                FixLabel = editable ? "Set Roughness to 1" : null,
                Fix = editable ? () =>
                {
                    Undo.RecordObject(material, "Set Roughness");
                    material.SetFloat("_Roughness", 1f);
                    EditorUtility.SetDirty(material);
                } : null,
            });
        }

        // a texture slot in the .mat file: its property name, then the referenced asset's GUID
        static readonly Regex TextureSlot = new(@"- (\w+):\s*\n\s*m_Texture: \{fileID: -?\d+, guid: ([0-9a-f]{32})", RegexOptions.Compiled);

        // GetTexture returns null both for an empty slot and a broken one; the file still holds the GUID of a texture that's gone
        static void CheckMissingTextures(Material material, string path, List<ValidationIssue> issues)
        {
            string fullPath = FileUtil.GetPhysicalPath(path);
            if (!File.Exists(fullPath)) return;
            var broken = new List<string>();
            foreach (Match slot in TextureSlot.Matches(File.ReadAllText(fullPath)))
            {
                // built-in textures resolve to a path too, so an empty path means the asset really is gone
                if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(slot.Groups[2].Value))) broken.Add(slot.Groups[1].Value);
            }
            if (broken.Count == 0) return;
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Message = $"\"{material.name}\" points at textures that no longer exist: {string.Join(", ", broken)}.",
                Context = material,
            });
        }

        // Unity keeps a material's values for properties its current shader doesn't have, so switching back restores them; after a migration they're only clutter
        static void CheckLeftovers(Material material, Shader shader, bool editable, List<ValidationIssue> issues)
        {
            var keep = ShaderPropertyNames(shader);
            var leftovers = SavedPropertyNames(material).Where(name => !keep.Contains(name)).ToList();
            if (leftovers.Count == 0) return;
            string sample = string.Join(", ", leftovers.Take(4)) + (leftovers.Count > 4 ? $" and {leftovers.Count - 4} more" : "");
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Message = $"\"{material.name}\" keeps {leftovers.Count} properties its shader ({shader.name}) doesn't have: {sample}. Left over from a previous shader.",
                Context = material,
                FixLabel = editable ? "Strip" : null,
                Fix = editable ? () => StripLeftovers(material, keep) : null,
            });
        }

        static HashSet<string> ShaderPropertyNames(Shader shader)
        {
            var names = new HashSet<string>();
            for (int i = 0; i < shader.GetPropertyCount(); i++) names.Add(shader.GetPropertyName(i));
            return names;
        }

        static IEnumerable<string> SavedPropertyNames(Material material)
        {
            var saved = new SerializedObject(material).FindProperty("m_SavedProperties");
            foreach (string listName in SavedPropertyLists)
            {
                var list = saved?.FindPropertyRelative(listName);
                if (list == null) continue;
                for (int i = 0; i < list.arraySize; i++) yield return list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue;
            }
        }

        static void StripLeftovers(Material material, HashSet<string> keep)
        {
            var serialized = new SerializedObject(material);
            var saved = serialized.FindProperty("m_SavedProperties");
            foreach (string listName in SavedPropertyLists)
            {
                var list = saved.FindPropertyRelative(listName);
                if (list == null) continue;
                // backwards, so deleting doesn't shift the elements still to visit
                for (int i = list.arraySize - 1; i >= 0; i--)
                {
                    if (!keep.Contains(list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue)) list.DeleteArrayElementAtIndex(i);
                }
            }
            // recorded for Undo like an Inspector edit
            serialized.ApplyModifiedProperties();
        }

        // a clone made without Git LFS has small text files where the images and models should be; Unity imports them as broken assets
        static void CheckLfsPointers(string[] folders, List<ValidationIssue> issues)
        {
            var header = new byte[LfsPointerHeader.Length];
            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                if (!folders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal))) continue;
                if (!BinaryExtensions.Contains(Path.GetExtension(path))) continue;
                // pointer files are about 130 bytes; anything large is real content, so most files are skipped without opening
                // a local package's assets live outside the project; this resolves Packages/... to where they really are
                string fullPath = FileUtil.GetPhysicalPath(path);
                var info = new FileInfo(fullPath);
                if (!info.Exists || info.Length > 1024) continue;
                using (var stream = File.OpenRead(fullPath))
                {
                    if (stream.Read(header, 0, header.Length) != header.Length) continue;
                }
                if (Encoding.ASCII.GetString(header) != LfsPointerHeader) continue;
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Message = $"{path} is a Git LFS pointer, not the real file. Run \"git lfs pull\" in the repository it came from.",
                    Context = AssetDatabase.LoadMainAssetAtPath(path),
                });
            }
        }

        // an installed package is read-only; a local or embedded one, like Saga while it's being developed, can be fixed in place
        static bool IsEditable(string path)
        {
            if (!path.StartsWith("Packages/", StringComparison.Ordinal)) return true;
            var package = PackageInfo.FindForAssetPath(path);
            return package != null && (package.source == PackageSource.Local || package.source == PackageSource.Embedded);
        }
    }

    // Saga > Validate Materials: every material problem in the project and Saga, or in the folder selected in the Project window
    public class SagaMaterialValidationWindow : EditorWindow
    {
        List<ValidationIssue> issues = new();
        Vector2 scroll;
        bool selectedFolderOnly;
        string scopeLabel;

        [MenuItem("Saga/Validate Materials", priority = 102)]
        static void Open()
        {
            var window = GetWindow<SagaMaterialValidationWindow>("Material Validation");
            window.Revalidate();
        }

        void Revalidate()
        {
            string[] folders = SagaMaterialValidator.DefaultFolders;
            scopeLabel = "Assets and Saga";
            if (selectedFolderOnly && SelectedFolder() is string folder)
            {
                folders = new[] { folder };
                scopeLabel = folder;
            }
            issues = SagaMaterialValidator.Validate(folders);
            Repaint();
        }

        // the folder clicked in the Project window, or the folder of a selected asset
        static string SelectedFolder()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (string.IsNullOrEmpty(path)) return null;
            return AssetDatabase.IsValidFolder(path) ? path : Path.GetDirectoryName(path)?.Replace('\\', '/');
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Revalidate", EditorStyles.toolbarButton, GUILayout.Width(80))) Revalidate();
                bool folderOnly = GUILayout.Toggle(selectedFolderOnly, "Selected folder only", EditorStyles.toolbarButton);
                if (folderOnly != selectedFolderOnly)
                {
                    selectedFolderOnly = folderOnly;
                    Revalidate();
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label(scopeLabel ?? "", EditorStyles.miniLabel);
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (issues.Count == 0) EditorGUILayout.HelpBox("No problems found.", MessageType.Info);
            bool fixedSomething = false;
            foreach (var issue in issues) fixedSomething |= ValidationIssueGUI.Draw(issue);
            EditorGUILayout.EndScrollView();

            if (fixedSomething)
            {
                AssetDatabase.SaveAssets();
                // after the layout pass, so the list isn't rebuilt halfway through drawing it
                EditorApplication.delayCall += Revalidate;
            }
        }
    }
}
