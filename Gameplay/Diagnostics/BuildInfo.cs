using System;
using System.IO;
using UnityEngine;

namespace Saga.Gameplay
{
    // what a bug report needs to be traced back: which build, and where its log is
    public static class BuildInfo
    {
        // Player Settings > Version; the label a playtester reads off the menu and types into the report
        public static string Version => Application.version;

        // Player.log in a build, Editor.log in the editor; empty where the platform writes no log file, or with -nolog
        public static string LogFolder
        {
            get
            {
                string logPath = Application.consoleLogPath;
                return string.IsNullOrEmpty(logPath) ? null : Path.GetDirectoryName(logPath);
            }
        }

        // only desktop has a file browser to open the folder in
        public static bool CanOpenLogFolder => LogFolder != null && (Application.isEditor || Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.OSXPlayer or RuntimePlatform.LinuxPlayer);

        // first line of every session's log, so a log sent in on its own still says which build wrote it
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LogVersion() => Debug.Log($"[BuildInfo] {Application.productName} {Version} (Unity {Application.unityVersion}, {Application.platform})");

        public static void OpenLogFolder()
        {
            if (!CanOpenLogFolder) return;
            // a file URI, not a bare path: OpenURL hands it to the OS, which opens a folder URI in Explorer or Finder; Uri also escapes spaces in the user name
            Application.OpenURL(new Uri(LogFolder + Path.DirectorySeparatorChar).AbsoluteUri);
        }
    }
}
