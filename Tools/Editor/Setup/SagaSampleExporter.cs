using System.IO;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Saga.Tools.Editor
{
    // samples live in the package's Samples~ folder, which Unity never imports, so they're authored in the testbed and copied over by this
    static class SagaSampleExporter
    {
        const string PackageName = "com.saltbox.saga";
        // testbed folder, then the sample folder it becomes; the names must match package.json's "samples"
        static readonly (string source, string sample)[] Samples =
        {
            ("Assets/Saga/Demo", "Demo"),
            ("Assets/Saga/Material Library", "Material Library"),
        };

        [MenuItem("Saga/Development/Export Samples")]
        static void Export()
        {
            var package = PackageInfo.FindForPackageName(PackageName);
            if (package == null)
            {
                EditorUtility.DisplayDialog("Saga", $"{PackageName} isn't in this project.", "OK");
                return;
            }
            // only an embedded or local-path package is writable; a git-URL install lives in Library/PackageCache and is rebuilt from the repo
            if (package.source != UnityEditor.PackageManager.PackageSource.Embedded && package.source != UnityEditor.PackageManager.PackageSource.Local)
            {
                EditorUtility.DisplayDialog("Saga", "Saga is installed read-only here. Export from the testbed, which references Saga by local path.", "OK");
                return;
            }

            string samplesRoot = Path.Combine(package.resolvedPath, "Samples~");
            int exported = 0;
            foreach (var (source, sample) in Samples)
            {
                string sourcePath = Path.GetFullPath(source);
                if (!Directory.Exists(sourcePath))
                {
                    Debug.LogWarning($"[SagaSampleExporter] {source} doesn't exist; {sample} skipped.");
                    continue;
                }
                string targetPath = Path.Combine(samplesRoot, sample);
                // replaced, not merged: a file deleted in the testbed has to disappear from the sample too
                if (Directory.Exists(targetPath)) Directory.Delete(targetPath, true);
                // with the .meta files, so GUIDs, and every reference between sample assets, survive the trip into another project
                CopyDirectory(sourcePath, targetPath);
                exported++;
            }
            Debug.Log($"[SagaSampleExporter] Exported {exported} sample(s) to {samplesRoot}.");
        }

        static void CopyDirectory(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            foreach (string directory in Directory.GetDirectories(from)) CopyDirectory(directory, Path.Combine(to, Path.GetFileName(directory)));
        }
    }
}
