using Saga.Gameplay;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Saga.Tools.Editor
{
    // keeps every Note Catalog and Glossary Catalog listing all the notes and glossary entries in the project, so a new one is never
    // left out and lost on load: after any note or entry is created, deleted, renamed or moved, and once more before a build
    class CatalogAutoRefresh : AssetPostprocessor, IPreprocessBuildWithReport
    {
        static bool queued;

        public int callbackOrder => 0;

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            // a deleted asset's type can't be looked up any more, so any deleted .asset counts
            if (!Touches(imported) && !Touches(moved) && !AnyAsset(deleted)) return;
            // after the import finishes: loading and saving assets from inside the import callback isn't reliable
            if (queued) return;
            queued = true;
            EditorApplication.delayCall += () =>
            {
                queued = false;
                RefreshAll();
            };
        }

        public void OnPreprocessBuild(BuildReport report) => RefreshAll();

        static bool Touches(string[] paths)
        {
            foreach (string path in paths)
            {
                if (!path.EndsWith(".asset")) continue;
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type == typeof(NoteAsset) || type == typeof(GlossaryEntry) || type == typeof(NoteCatalog) || type == typeof(GlossaryCatalog)) return true;
            }
            return false;
        }

        static bool AnyAsset(string[] paths)
        {
            foreach (string path in paths)
            {
                if (path.EndsWith(".asset")) return true;
            }
            return false;
        }

        [MenuItem("Saga/Refresh Note and Glossary Catalogs")]
        static void RefreshAll()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:NoteCatalog"))
            {
                var catalog = AssetDatabase.LoadAssetAtPath<NoteCatalog>(AssetDatabase.GUIDToAssetPath(guid));
                if (catalog != null && catalog.FindAllNotes()) AssetDatabase.SaveAssetIfDirty(catalog);
            }
            foreach (string guid in AssetDatabase.FindAssets("t:GlossaryCatalog"))
            {
                var catalog = AssetDatabase.LoadAssetAtPath<GlossaryCatalog>(AssetDatabase.GUIDToAssetPath(guid));
                if (catalog != null && catalog.FindAllEntries()) AssetDatabase.SaveAssetIfDirty(catalog);
            }
        }
    }
}
