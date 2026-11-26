using System;
using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // one screen for both directions: Save lists the manual slots to write into, Load lists every slot that holds a save
    public class SaveSlotScreen : UIScreen
    {
        public enum Mode { Save, Load }

        const string SlotClass = "save-slot";

        readonly Mode mode;
        readonly ScrollView list;
        // returns whether it went through; a failed save stays on screen and says so
        readonly Func<string, bool> choose;
        // loaded from disk per open; textures aren't garbage collected, so each one is destroyed by hand
        readonly List<Texture2D> thumbnails = new();
        readonly ConfirmScreen confirm = new();

        public SaveSlotScreen(VisualTreeAsset template, Mode mode, Func<string, bool> choose) : base(template)
        {
            this.mode = mode;
            this.choose = choose;
            UIStrings.Bind(Root.Q<MenuPanel>(), nameof(MenuPanel.Title), mode == Mode.Save ? "saves.save_title" : "menu.load_game");
            list = Root.Q<ScrollView>("slots");
            // a gamepad stepping past the last visible row would otherwise move focus off the bottom edge
            list.RegisterCallback<FocusInEvent>(focusEvent =>
            {
                if (focusEvent.target is VisualElement row) list.ScrollTo(row);
            });
            Root.Q<Button>("back").clicked += Close;
        }

        // read fresh on every open: autosaves and this screen's own saves change the files underneath it
        protected override void OnOpened() => Fill(null);

        protected override void OnClosed() => ReleaseThumbnails();

        void Fill(string focusSlot)
        {
            list.Clear();
            ReleaseThumbnails();
            MenuButton firstEnabled = null;
            MenuButton requested = null;
            foreach (string slot in SaveSlots.All)
            {
                // the game writes the autosave; the player can load it but never pick it to save into
                if (mode == Mode.Save && slot == SaveSlots.Autosave) continue;
                var save = SaveGame.Load(slot);
                var row = BuildRow(slot, save);
                // nothing to load from an empty slot; saving into one is fine
                row.SetEnabled(mode == Mode.Save || save != null);
                list.Add(row);
                if (row.enabledSelf && firstEnabled == null) firstEnabled = row;
                if (slot == focusSlot) requested = row;
            }
            // UIScreen focuses this class when the screen opens
            firstEnabled?.AddToClassList(DefaultFocusClass);
            // a refill after saving replaced the focused row, so focus goes to its replacement; deferred because a new element can't take focus until styles resolve
            if (requested != null) Root.schedule.Execute(() => requested.Focus());
        }

        MenuButton BuildRow(string slot, SaveGame save)
        {
            var row = new MenuButton();
            row.AddToClassList(SlotClass);

            var picture = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            picture.AddToClassList(SlotClass + "__thumbnail");
            var texture = save != null ? SaveThumbnail.Load(slot) : null;
            if (texture != null)
            {
                thumbnails.Add(texture);
                picture.image = texture;
            }
            row.Add(picture);

            var text = new VisualElement { pickingMode = PickingMode.Ignore };
            text.AddToClassList(SlotClass + "__text");
            text.Add(MakeLabel(SaveSlots.DisplayName(slot), SlotClass + "__name"));
            // a snapshot, not a binding: the rows are rebuilt every time the screen opens
            var detail = MakeLabel(save != null ? Describe(save) : UIStrings.Get("saves.empty"), SlotClass + "__detail");
            text.Add(detail);
            row.Add(text);

            row.clicked += () => OnChosen(slot, save != null, detail);
            RegisterMenuItem(row);
            return row;
        }

        void OnChosen(string slot, bool occupied, Label detail)
        {
            // an empty slot has nothing to lose, so it saves straight away
            if (mode == Mode.Save && occupied)
            {
                confirm.Ask(UIStrings.Get("saves.overwrite_title", SaveSlots.DisplayName(slot)), UIStrings.Get("saves.overwrite_body"), UIStrings.Get("saves.overwrite_action"), () => Commit(slot, detail));
                Open(confirm);
                return;
            }
            Commit(slot, detail);
        }

        void Commit(string slot, Label detail)
        {
            bool done = choose(slot);
            // a load hands off to the scene loader; this screen goes with the scene
            if (mode == Mode.Load) return;
            if (done) Fill(slot);
            else detail.text = UIStrings.Get("saves.failed");
        }

        static string Describe(SaveGame save)
        {
            var played = TimeSpan.FromSeconds(save.playSeconds);
            // TotalHours, not Hours, so a run past a day reads 25:00:00 instead of wrapping to 1:00:00
            string playtime = $"{(int)played.TotalHours}:{played.Minutes:00}:{played.Seconds:00}";
            // saves from before the location field fall back to the scene's file name
            string place = string.IsNullOrEmpty(save.location) ? save.sceneName : save.location;
            // "g" is the language's own short date and time; a fixed pattern would put English month names and day-month order in every language
            string savedAt = save.SavedAt.ToLocalTime().ToString("g", UIStrings.Format);
            return $"{place}   {playtime}   {savedAt}";
        }

        static Label MakeLabel(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }

        void ReleaseThumbnails()
        {
            foreach (var texture in thumbnails) UnityEngine.Object.Destroy(texture);
            thumbnails.Clear();
        }
    }
}
