using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Saga.Gameplay;
using Saga.Rendering;
using Saga.UI;
using Saga.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Saga.DevTools
{
    // commands for systems Saga ships; a game registers its own the same way, from an assembly with this one's define constraint
    static class BuiltInCommands
    {
        const string BufferViewShaderName = "Hidden/Saga/BufferView";
        // same default as the editor's debug view window: eye depth in metres that shows as white
        const float DefaultDepthRange = 32f;

        static float depthRange = DefaultDepthRange;
        // one instance per distinct line, so typing the same command again extends the line on screen the way a repeating sound would
        static readonly Dictionary<string, LiteralCaption> typedCaptions = new();
        // the mode TAA replaced on each camera, so taa off hands back FXAA or SMAA instead of leaving the camera with none
        static readonly Dictionary<Camera, AntialiasingMode> modesBeforeTaa = new();

        public static void Register()
        {
            depthRange = DefaultDepthRange;
            modesBeforeTaa.Clear();
            // created at runtime, so nothing destroys them when Play ends; last session's are cleared here
            foreach (var caption in typedCaptions.Values)
            {
                if (caption != null) Object.Destroy(caption);
            }
            typedCaptions.Clear();
            DebugCommands.Register("tp", "tp [x y z] [yaw]", "Teleport the player, or print where they are", Teleport);
            DebugCommands.Register("timescale", "timescale [scale]", "Set or print the gameplay time scale", TimeScale);
            DebugCommands.Register("scenes", "scenes", "List the scenes in the build", _ => ListScenes());
            DebugCommands.Register("load", "load <scene>", "Load a scene from the build by name", LoadScene);
            DebugCommands.Register("note", "note <name|all>", "Collect a note into the journal", GiveNote);
            DebugCommands.Register("poi", "poi <name|all>", "Reveal a map location, or every one in the loaded scenes", RevealPoi);
            DebugCommands.Register("view", "view off | surface <mode> | buffer <mode> [depth range]", "Saga debug views", View);
            DebugCommands.Register("graph", "graph [on|off]", "Toggle the frame-time graph", Graph);
            DebugCommands.Register("grass", "grass [on|off]", "Toggle every Saga grass component, for timing what grass costs", Grass);
            DebugCommands.Register("taa", "taa [on|off]", "Toggle temporal anti-aliasing on every game camera", Taa);
            DebugCommands.Register("pso", "pso [trace start|trace stop|misses]", "Shader warmup status, pipeline state tracing, and saving what the warmup missed", Pso);
            DebugCommands.Register("caption", "caption speech|sound \"text\" [\"speaker\"] [seconds] | caption <asset name>", "Post a caption to the caption HUD", PostCaption);
        }

        static string Pso(string[] arguments)
        {
            if (arguments.Length == 0)
            {
                string warmup = ShaderWarmup.ActiveName == null
                    ? $"No warmup collection for {SystemInfo.graphicsDeviceType}."
                    : $"Warming {ShaderWarmup.ActiveName}: {ShaderWarmup.Progress:P0}{(ShaderWarmup.IsComplete ? " (done)" : "")}";
                var misses = ShaderWarmup.CacheMisses;
                string missed = misses != null ? $"\nMissed so far: {misses.variantCount} variants, {misses.totalGraphicsStateCount} states" : "";
                return warmup + missed + (ShaderWarmup.IsTracing ? "\nTracing." : "");
            }

            string verb = string.Join(" ", arguments).ToLowerInvariant();
            if (verb == "trace start")
            {
                if (ShaderWarmup.IsTracing) return "Already tracing.";
                return ShaderWarmup.BeginTrace() ? "Tracing. Play through everything the build should warm, then pso trace stop." : "Tracing didn't start on this graphics API.";
            }
            if (verb == "trace stop")
            {
                string path = ShaderWarmup.EndTrace();
                return path != null ? $"Saved {path}" : "Not tracing.";
            }
            if (verb == "misses")
            {
                string path = ShaderWarmup.SaveCacheMisses();
                return path != null ? $"Saved {path}" : "Nothing missed yet, or cache-miss tracing is off.";
            }
            throw new ArgumentException($"Unknown pso command '{verb}'.");
        }

        static string PostCaption(string[] arguments)
        {
            if (arguments.Length == 0) throw new ArgumentException("Needs speech, sound, or a Caption asset's name.");
            string first = arguments[0].ToLowerInvariant();

            if (first != "speech" && first != "sound")
            {
                // a Caption asset already in memory, e.g. one a scene object references
                foreach (var asset in Resources.FindObjectsOfTypeAll<Caption>())
                {
                    if (!string.Equals(asset.name, arguments[0], StringComparison.OrdinalIgnoreCase)) continue;
                    Captions.Post(asset);
                    return CaptionPostedReply(asset.CaptionKind);
                }
                return $"No loaded Caption named '{arguments[0]}'.";
            }

            if (arguments.Length < 2) throw new ArgumentException("Needs the caption's text, in quotes if it has spaces.");
            var kind = first == "speech" ? Caption.Kind.Speech : Caption.Kind.Sound;
            string text = arguments[1];
            // a trailing number is the sound's length; anything else after the text is the speaker
            string speaker = null;
            float seconds = 0f;
            for (int i = 2; i < arguments.Length; i++)
            {
                if (float.TryParse(arguments[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)) seconds = parsed;
                else speaker = arguments[i];
            }

            string cacheKey = $"{kind}|{speaker}|{text}";
            if (!typedCaptions.TryGetValue(cacheKey, out var caption) || caption == null)
            {
                caption = LiteralCaption.Create(kind, text, speaker);
                typedCaptions[cacheKey] = caption;
            }
            Captions.Post(caption, seconds);
            return CaptionPostedReply(kind);
        }

        // the two things that make a posted caption look like it did nothing
        static string CaptionPostedReply(Caption.Kind kind)
        {
            bool wanted = kind == Caption.Kind.Speech ? GameSettings.Current.Subtitles : GameSettings.Current.SoundCaptions;
            if (!wanted) return $"Posted, but {(kind == Caption.Kind.Speech ? "Subtitles" : "Sound Captions")} is off in Settings > Audio.";
            // the console pauses the game's audio, and the HUD counts down only while audio plays, so the line waits behind the console
            return "Posted; it shows when the console closes. No CaptionHud in the scene means nothing shows.";
        }

        static string Teleport(string[] arguments)
        {
            // looked up per call: a handler that kept the player from registration would point at a destroyed one after a scene load
            var player = Object.FindAnyObjectByType<PlayerMotor>();
            if (player == null) return "No PlayerMotor in the loaded scenes.";
            if (arguments.Length == 0)
            {
                Vector3 position = player.transform.position;
                return $"{position.x:0.##} {position.y:0.##} {position.z:0.##}   yaw {player.transform.eulerAngles.y:0}";
            }
            if (arguments.Length < 3) throw new ArgumentException("Needs x, y and z.");

            var target = new Vector3(ParseFloat(arguments[0]), ParseFloat(arguments[1]), ParseFloat(arguments[2]));
            // yaw only: pitch belongs to FirstPersonLook
            float yaw = arguments.Length > 3 ? ParseFloat(arguments[3]) : player.transform.eulerAngles.y;
            player.Teleport(target, Quaternion.Euler(0f, yaw, 0f));
            return null;
        }

        static string TimeScale(string[] arguments)
        {
            if (arguments.Length == 0) return $"timescale {GameTime.Scale:0.###}";
            GameTime.Scale = ParseFloat(arguments[0]);
            // the console holds the game paused, so the new scale only shows once it closes
            return GameTime.IsSuspended ? $"timescale {GameTime.Scale:0.###} (applies when the console closes)" : null;
        }

        static string ListScenes()
        {
            var text = new StringBuilder();
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                text.Append(Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i))).Append('\n');
            }
            return text.Length > 0 ? text.ToString().TrimEnd() : "No scenes in the build list.";
        }

        static string LoadScene(string[] arguments)
        {
            if (arguments.Length == 0) throw new ArgumentException("Needs a scene name.");
            string path = FindScenePath(arguments[0]);
            if (path == null) return $"'{arguments[0]}' isn't in the build list. Type scenes for the list.";
            if (SceneLoader.IsLoading) return "A load is already running.";

            var uiRoot = Object.FindAnyObjectByType<UIRoot>();
            // closed once the cover is opaque, like Quit to Menu; closing first would unpause the game under the fade
            SceneLoader.Load(path, () =>
            {
                if (uiRoot != null) uiRoot.Screens.PopAll();
            });
            return null;
        }

        // by name, so nobody has to type a full asset path into the console
        static string FindScenePath(string sceneName)
        {
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (string.Equals(Path.GetFileNameWithoutExtension(path), sceneName, StringComparison.OrdinalIgnoreCase)) return path;
            }
            return null;
        }

        static string GiveNote(string[] arguments)
        {
            if (arguments.Length == 0) throw new ArgumentException("Needs a note name, or all.");
            bool all = string.Equals(arguments[0], "all", StringComparison.OrdinalIgnoreCase);

            // notes already in memory; in a build that's the catalog the scene's JournalSaveable references, since AssetDatabase doesn't exist there
            int added = 0;
            foreach (var note in Resources.FindObjectsOfTypeAll<NoteAsset>())
            {
                if (!all && !string.Equals(note.name, arguments[0], StringComparison.OrdinalIgnoreCase)) continue;
                if (!Journal.Add(note)) continue;
                // posted like a real pickup, so the toast shows up as it would in play
                Notifications.Post(new Notification(GameplayStrings.Get("notify.item_collected"), note.Title, note.Image));
                added++;
            }

            if (added > 0) return $"Collected {added} note{(added == 1 ? "" : "s")}.";
            return all ? "No uncollected notes are loaded." : $"No uncollected note named '{arguments[0]}' is loaded.";
        }

        static string RevealPoi(string[] arguments)
        {
            if (arguments.Length == 0) throw new ArgumentException("Needs a location name, or all.");
            bool all = string.Equals(arguments[0], "all", StringComparison.OrdinalIgnoreCase);
            // a name can have spaces, e.g. poi camp cabins
            string name = string.Join(" ", arguments);

            // only markers in the loaded scenes: the map lists no others, and a marker's id lives on the marker
            int revealed = 0;
            foreach (var marker in MapMarker.Active)
            {
                if (marker == null || marker.IsRevealed) continue;
                if (!all && !string.Equals(marker.Label, name, StringComparison.OrdinalIgnoreCase)) continue;
                // all of them at once would bury the screen in toasts; one goes through Reveal, toast and all, like a real find
                if (all) Map.Discover(marker.Id);
                else marker.Reveal();
                revealed++;
            }

            if (revealed > 0) return $"Revealed {revealed} location{(revealed == 1 ? "" : "s")}.";
            return all ? "Every location in the loaded scenes is already revealed." : $"No hidden location named '{name}' is loaded.";
        }

        static string View(string[] arguments)
        {
            if (arguments.Length == 0) return $"surface {SagaDebugView.SurfaceView}, buffer {SagaDebugView.BufferView}";
            string target = arguments[0].ToLowerInvariant();

            if (target == "off")
            {
                SagaDebugView.Clear();
                return null;
            }

            if (target == "surface")
            {
                if (arguments.Length < 2) return "Modes: " + string.Join(", ", Enum.GetNames(typeof(SagaSurfaceDebugView)));
                var mode = ParseEnum<SagaSurfaceDebugView>(arguments[1]);
                SagaDebugView.Set(mode, SagaDebugView.BufferView, depthRange);
                return null;
            }

            if (target == "buffer")
            {
                if (arguments.Length < 2) return "Modes: " + string.Join(", ", Enum.GetNames(typeof(SagaBufferDebugView)));
                var mode = ParseEnum<SagaBufferDebugView>(arguments[1]);
                // a build only ships shaders something references, and Shader.Find isn't a reference
                if (mode != SagaBufferDebugView.Off && Shader.Find(BufferViewShaderName) == null) return $"{BufferViewShaderName} isn't in this build. Add it to Always Included Shaders.";
                if (arguments.Length > 2) depthRange = Mathf.Max(0.01f, ParseFloat(arguments[2]));
                SagaDebugView.Set(SagaDebugView.SurfaceView, mode, depthRange);
                return null;
            }

            throw new ArgumentException($"Unknown view '{arguments[0]}'.");
        }

        static string Graph(string[] arguments)
        {
            bool show = arguments.Length == 0 ? !FrameTimeOverlay.Visible : ParseSwitch(arguments[0]);
            FrameTimeOverlay.Visible = show;
            return null;
        }

        static string Grass(string[] arguments)
        {
            // found per call, like the player: a scene load replaces them
            SagaGrass[] grasses = Object.FindObjectsByType<SagaGrass>(FindObjectsSortMode.None);
            if (grasses.Length == 0) return "No SagaGrass in the loaded scenes.";

            // with no argument, any grass still drawing means the toggle turns it all off
            bool anyEnabled = Array.Exists(grasses, grass => grass.enabled);
            bool show = arguments.Length == 0 ? !anyEnabled : ParseSwitch(arguments[0]);
            foreach (SagaGrass grass in grasses)
                grass.enabled = show;
            return $"grass {(show ? "on" : "off")} ({grasses.Length} component{(grasses.Length == 1 ? "" : "s")})";
        }

        static string Taa(string[] arguments)
        {
            // base cameras only: an overlay camera renders into its base camera's target, which owns the anti-aliasing
            var cameras = new List<UniversalAdditionalCameraData>();
            foreach (Camera camera in Camera.allCameras)
            {
                if (camera.cameraType != CameraType.Game) continue;
                var cameraData = camera.GetUniversalAdditionalCameraData();
                if (cameraData.renderType == CameraRenderType.Base) cameras.Add(cameraData);
            }
            if (cameras.Count == 0) return "No enabled game cameras.";

            // with no argument, any camera still running TAA means the toggle turns it off everywhere
            bool anyOn = cameras.Exists(cameraData => cameraData.antialiasing == AntialiasingMode.TemporalAntiAliasing);
            bool enable = arguments.Length == 0 ? !anyOn : ParseSwitch(arguments[0]);
            foreach (var cameraData in cameras)
            {
                var camera = cameraData.GetComponent<Camera>();
                if (enable && cameraData.antialiasing != AntialiasingMode.TemporalAntiAliasing)
                {
                    modesBeforeTaa[camera] = cameraData.antialiasing;
                    cameraData.antialiasing = AntialiasingMode.TemporalAntiAliasing;
                }
                else if (!enable && cameraData.antialiasing == AntialiasingMode.TemporalAntiAliasing)
                {
                    cameraData.antialiasing = modesBeforeTaa.TryGetValue(camera, out var previous) ? previous : AntialiasingMode.None;
                    modesBeforeTaa.Remove(camera);
                }
            }

            string reply = $"taa {(enable ? "on" : "off")} ({cameras.Count} camera{(cameras.Count == 1 ? "" : "s")})";
            // URP skips TAA when MSAA is on, so the switch would look like it did nothing
            if (enable && UniversalRenderPipeline.asset != null && UniversalRenderPipeline.asset.msaaSampleCount > 1)
                reply += $"\nMSAA is {UniversalRenderPipeline.asset.msaaSampleCount}x on the active URP asset; URP won't run TAA until it's off.";
            return reply;
        }

        // invariant: on a machine set to a comma decimal separator, "0.5" would otherwise fail to parse
        static float ParseFloat(string text)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) return value;
            throw new ArgumentException($"'{text}' isn't a number.");
        }

        static T ParseEnum<T>(string text) where T : struct, Enum
        {
            if (Enum.TryParse(text, true, out T value) && Enum.IsDefined(typeof(T), value)) return value;
            throw new ArgumentException($"Unknown mode '{text}'. Modes: {string.Join(", ", Enum.GetNames(typeof(T)))}");
        }

        static bool ParseSwitch(string text)
        {
            if (text is "on" or "1" or "true") return true;
            if (text is "off" or "0" or "false") return false;
            throw new ArgumentException($"'{text}' isn't on or off.");
        }
    }
}
