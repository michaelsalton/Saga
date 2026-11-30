using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Saga.Tools.Editor
{
    public enum ValidationSeverity { Warning, Error }

    // one problem a Saga validator found, with what to select and, where the right answer is clear, how to fix it
    public class ValidationIssue
    {
        public ValidationSeverity Severity;
        public string Message;
        // selected and pinged by the window's Select button, and the Console line's context
        public Object Context;
        public string FixLabel;
        public Action Fix;
    }

    // the scene and material windows draw their issues the same way
    static class ValidationIssueGUI
    {
        // true when its fix ran, so the window knows to validate again
        public static bool Draw(ValidationIssue issue)
        {
            var type = issue.Severity == ValidationSeverity.Error ? MessageType.Error : MessageType.Warning;
            EditorGUILayout.HelpBox(issue.Message, type);
            bool fixedIt = false;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(issue.Context == null))
                {
                    if (GUILayout.Button("Select", GUILayout.Width(70)))
                    {
                        Selection.activeObject = issue.Context;
                        EditorGUIUtility.PingObject(issue.Context);
                    }
                }
                if (issue.Fix != null && GUILayout.Button(issue.FixLabel ?? "Fix", GUILayout.MinWidth(70)))
                {
                    issue.Fix();
                    fixedIt = true;
                }
            }
            return fixedIt;
        }
    }
}
