using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace Saga.Tools.Editor
{
    // fills the SagaUI table with every key Saga's menus use and its English text; adds what's missing, never overwrites an edited entry
    public static class SagaStringSeeder
    {
        const string CollectionName = "SagaUI";
        const string EnglishLocale = "en-US";

        // key, English; option lists are one entry split on commas by LocalizedStringList, and {0} {1} are string.Format placeholders
        static readonly (string key, string english)[] Entries =
        {
            ("common.back", "Back"),
            ("common.cancel", "Cancel"),
            ("common.close", "Close"),
            ("common.confirm", "Confirm"),
            ("common.reset", "Reset"),
            ("common.resume", "Resume"),

            ("menu.continue", "Continue"),
            ("menu.new_game", "New Game"),
            ("menu.load_game", "Load Game"),
            ("menu.settings", "Settings"),
            ("menu.credits", "Credits"),
            ("menu.quit", "Quit"),

            ("pause.title", "Paused"),
            ("pause.save", "Save"),
            ("pause.quit_to_menu", "Quit to Menu"),
            ("pause.quit_confirm_title", "Quit to menu?"),
            ("pause.quit_confirm_body", "Progress since your last save will be lost."),

            ("pause.photo_mode", "Photo Mode"),
            ("photo.title", "Photo Mode"),
            ("photo.fov", "Field of View"),
            ("photo.roll", "Roll"),
            ("photo.exposure", "Exposure"),
            ("photo.contrast", "Contrast"),
            ("photo.saturation", "Saturation"),
            ("photo.vignette", "Vignette"),
            ("photo.depth_of_field", "Depth of Field"),
            ("photo.focus_distance", "Focus Distance"),
            ("photo.aperture", "Aperture"),
            ("photo.time_of_day", "Time of Day"),
            ("photo.resolution", "Resolution"),
            ("photo.take", "Take Photo"),
            ("photo.hide_panel", "Hide Panel"),
            ("photo.open_folder", "Open Photos Folder"),
            ("photo.saved", "Photo saved"),
            ("photo.camera_hints", "Right mouse or right stick: look   WASD or left stick: move   Q/E or triggers: down/up   Space or A: take photo   Tab or Y: show panel"),

            ("settings.display", "Display"),
            ("settings.graphics", "Graphics"),
            ("settings.controls", "Controls"),
            ("settings.key_bindings", "Key Bindings"),
            ("settings.audio", "Audio"),
            ("settings.open_logs", "Open Log Folder"),

            ("display.window_mode", "Window Mode"),
            ("display.window_mode_options", "Fullscreen,Borderless,Windowed"),
            ("display.resolution", "Resolution"),
            ("display.vsync", "VSync"),
            ("display.max_frame_rate", "Max Frame Rate"),
            ("display.unlimited", "Unlimited"),
            ("display.brightness", "Brightness"),
            ("display.ui_scale", "UI Scale"),
            ("display.color_filter", "Colour Filter"),
            ("display.color_filter_options", "Off,Protanopia,Deuteranopia,Tritanopia"),
            ("display.color_filter_strength", "Filter Strength"),
            ("display.reduce_flashing", "Reduce Flashing and Shake"),

            ("graphics.texture_quality", "Texture Quality"),
            ("graphics.shadow_quality", "Shadow Quality"),
            ("graphics.quality_options", "Low,Medium,High,Ultra"),
            ("graphics.render_scale", "Render Scale"),
            ("graphics.upscaler", "Upscaler"),
            ("graphics.upscaler_bilinear", "Bilinear"),
            ("graphics.upscaler_fsr1", "FSR 1"),
            ("graphics.upscaler_stp", "STP"),
            ("graphics.upscaler_fsr2", "FSR 2"),
            ("graphics.upscaler_dlss", "DLSS"),
            ("graphics.ambient_occlusion", "Ambient Occlusion"),
            ("graphics.field_of_view", "Field of View"),

            ("controls.mouse_sensitivity", "Mouse Sensitivity"),
            ("controls.stick_sensitivity", "Stick Sensitivity"),
            ("controls.invert_y", "Invert Y"),
            ("controls.crouch", "Crouch"),
            ("controls.sprint", "Sprint"),
            ("controls.hold_toggle_options", "Hold,Toggle"),
            ("controls.vibration", "Vibration"),
            ("controls.head_bob", "Head Bob"),
            ("controls.idle_sway", "Idle Sway"),

            ("audio.master", "Master Volume"),
            ("audio.music", "Music"),
            ("audio.effects", "Effects"),
            ("audio.voice", "Voice"),
            ("audio.interface", "Interface"),
            ("audio.subtitles", "Subtitles"),
            ("audio.sound_captions", "Sound Captions"),
            ("audio.caption_size", "Caption Size"),
            ("audio.caption_size_options", "Small,Medium,Large,Extra Large"),

            ("captions.speech_format", "{0}: {1}"),
            ("captions.sound_format", "[{0}]"),

            ("bindings.keyboard_mouse", "Keyboard & Mouse"),
            ("bindings.gamepad", "Gamepad"),
            ("bindings.press_key", "Press a key"),
            ("bindings.press_button", "Press a button"),
            ("bindings.composite_row", "{0} {1}"),
            ("bindings.part_up", "Forward"),
            ("bindings.part_down", "Back"),
            ("bindings.part_left", "Left"),
            ("bindings.part_right", "Right"),

            // Saga's Player map; a game adds action.<Name> for its own actions
            ("action.Move", "Move"),
            ("action.Look", "Look"),
            ("action.Jump", "Jump"),
            ("action.Sprint", "Sprint"),
            ("action.Crouch", "Crouch"),
            ("action.Walk", "Walk"),
            ("action.Interact", "Interact"),
            ("action.Pause", "Pause"),
            ("action.GameMenu", "Game Menu"),
            ("action.Torch", "Torch"),

            ("game_menu.journal", "Journal"),
            ("game_menu.glossary", "Glossary"),
            ("game_menu.no_journal", "No journal entries yet"),
            ("game_menu.no_glossary", "No glossary entries yet"),
            ("game_menu.switch_tab", "Switch tab"),
            ("journal.untitled", "Untitled"),
            ("inspect.hints", "Drag or stick: turn   Scroll or triggers: zoom   Esc or B: put down"),
            ("inspect.found", "Found: {0}. Added to your journal."),
            ("journal.select_entry", "Select an entry to read"),

            ("loading.continue", "Press any button to continue"),
            ("startup.continue", "Press any button to continue"),

            ("saves.save_title", "Save Game"),
            ("saves.empty", "Empty"),
            ("saves.failed", "Save failed"),
            ("saves.overwrite_title", "Overwrite {0}?"),
            ("saves.overwrite_body", "The save in this slot will be replaced."),
            ("saves.overwrite_action", "Overwrite"),
            ("saves.autosave", "Autosave"),
            ("saves.slot", "Slot {0}"),

            ("notify.game_saved", "Game saved"),
            ("notify.item_collected", "Item collected"),
            ("notify.glossary_entry", "New glossary entry"),
        };

        // for the setup page: how many of Saga's keys the English table lacks; -1 when there's no table to check
        internal static int MissingCount()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(CollectionName);
            if (collection == null || collection.GetTable(EnglishLocale) is not StringTable english) return -1;
            int missing = 0;
            foreach (var (key, _) in Entries)
            {
                var existing = english.GetEntry(key);
                if (existing == null || string.IsNullOrEmpty(existing.Value)) missing++;
            }
            return missing;
        }

        [MenuItem("Saga/Localization/Add Missing SagaUI Strings")]
        internal static void Seed()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(CollectionName);
            if (collection == null)
            {
                Debug.LogError($"[SagaStringSeeder] No string table collection named {CollectionName}.");
                return;
            }
            if (collection.GetTable(EnglishLocale) is not StringTable english)
            {
                Debug.LogError($"[SagaStringSeeder] {CollectionName} has no {EnglishLocale} table.");
                return;
            }

            int added = 0;
            foreach (var (key, text) in Entries)
            {
                // an entry someone already wrote stays as written
                var existing = english.GetEntry(key);
                if (existing != null && !string.IsNullOrEmpty(existing.Value)) continue;
                // adds the key to the shared key list too, which gives it the id every language's table uses
                english.AddEntry(key, text);
                added++;
            }

            // edits made through the API aren't saved unless both assets are marked changed
            EditorUtility.SetDirty(english);
            EditorUtility.SetDirty(collection.SharedData);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SagaStringSeeder] Added {added} entries to {CollectionName} ({Entries.Length - added} already present).");
        }
    }
}
