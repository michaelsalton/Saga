using Saga.Gameplay;
using Saga.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Saga.DevTools
{
    // spawns itself: a component from this assembly placed in a scene would be a missing script in a release build, where the assembly doesn't exist
    [DisallowMultipleComponent]
    public class DebugConsole : MonoBehaviour
    {
        enum LogFilter { Off, Warnings, All }

        static readonly Color WarningColor = new(0.95f, 0.8f, 0.35f);
        static readonly Color ErrorColor = new(1f, 0.45f, 0.4f);
        static readonly Color InfoColor = new(0.6f, 0.65f, 0.7f);

        static DebugConsole instance;

        InputAction toggleAction;
        ConsoleScreen screen;
        // warnings and up by default: a Debug.Log every frame would bury command output, and each line here is a UI element
        LogFilter logFilter = LogFilter.Warnings;

        // the console's screen, for commands that print or close it; null before the first scene loads
        public static ConsoleScreen Screen => instance != null ? instance.screen : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Spawn()
        {
            var host = new GameObject("DebugConsole");
            // a Single load destroys everything in the open scenes; this moves the console out of them
            DontDestroyOnLoad(host);
            instance = host.AddComponent<DebugConsole>();
            BuiltInCommands.Register();
        }

        void Awake()
        {
            screen = new ConsoleScreen();
            // made in code instead of the controls asset, which ships in release builds and lists its actions on the rebinding page
            toggleAction = new InputAction("ToggleConsole", InputActionType.Button, "<Keyboard>/backquote");
            DebugCommands.Register("clear", "clear", "Clear the console", _ =>
            {
                screen.ClearOutput();
                return null;
            });
            DebugCommands.Register("log", "log [off|warnings|all]", "Choose which Debug.Log messages show here", SetLogFilter);
        }

        void OnEnable()
        {
            toggleAction.performed += OnTogglePerformed;
            toggleAction.Enable();
            // main-thread only; the threaded variant could arrive mid-layout from a job or loader thread, and UI elements aren't thread-safe
            Application.logMessageReceived += OnLogMessage;
        }

        void OnDisable()
        {
            toggleAction.performed -= OnTogglePerformed;
            toggleAction.Disable();
            Application.logMessageReceived -= OnLogMessage;
        }

        string SetLogFilter(string[] arguments)
        {
            if (arguments.Length == 0) return $"log {logFilter.ToString().ToLowerInvariant()}";
            if (!System.Enum.TryParse(arguments[0], true, out LogFilter filter)) throw new System.ArgumentException($"'{arguments[0]}' isn't off, warnings or all.");
            logFilter = filter;
            return null;
        }

        // in a build there's no Unity console, so without this an error is only in Player.log, where nobody looks mid-playtest
        void OnLogMessage(string message, string stackTrace, LogType type)
        {
            if (logFilter == LogFilter.Off) return;
            bool isError = type is LogType.Error or LogType.Exception or LogType.Assert;
            if (logFilter == LogFilter.Warnings && !isError && type != LogType.Warning) return;

            Color color = isError ? ErrorColor : type == LogType.Warning ? WarningColor : InfoColor;
            // the top frame says where it was thrown; the full trace stays in Player.log
            if (type == LogType.Exception && !string.IsNullOrEmpty(stackTrace)) message += "\n  at " + FirstLine(stackTrace);
            screen.Print(message, color);
        }

        static string FirstLine(string text)
        {
            int end = text.IndexOf('\n');
            return end < 0 ? text.Trim() : text[..end].Trim();
        }

        void OnDestroy()
        {
            toggleAction.Dispose();
            if (instance == this) instance = null;
        }

        void OnTogglePerformed(InputAction.CallbackContext _)
        {
            // looked up per press: every scene brings its own UIRoot, and the last one was destroyed with its scene
            var uiRoot = FindAnyObjectByType<UIRoot>();
            if (uiRoot == null) return;
            var stack = uiRoot.Screens;

            if (screen.IsOpen)
            {
                // something opened over the console; closing from underneath would pop that instead
                if (stack.Top == screen) stack.Pop();
                return;
            }

            // a rebind is waiting for this key as its new binding
            if (stack.Top?.IsCapturingInput == true) return;
            // the loading cover owns suspension until it lifts
            if (SceneLoader.IsLoading) return;
            stack.Push(screen);
        }
    }
}
