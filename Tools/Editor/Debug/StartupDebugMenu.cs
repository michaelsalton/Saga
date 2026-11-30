using Saga.UI;
using UnityEditor;
using UnityEngine;

namespace Saga.Tools.Editor
{
    // first-launch cards show once per machine; testing them again means forgetting that they were shown
    public static class StartupDebugMenu
    {
        [MenuItem("Saga/Debug/Reset First Launch")]
        static void ResetFirstLaunch()
        {
            StartupScreen.ResetFirstLaunch();
            Debug.Log("[StartupDebugMenu] First-launch cards will show again on the next start.");
        }
    }
}
