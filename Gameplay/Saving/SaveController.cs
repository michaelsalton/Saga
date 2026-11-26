using System;
using UnityEngine;

namespace Saga.Gameplay
{
    // decides when to save; what gets saved is whatever ISaveable systems are registered
    [DisallowMultipleComponent]
    public class SaveController : MonoBehaviour
    {
        [SerializeField] PlayerTravel travel;
        // shown in the slot list; left empty, the scene's name is split at its capitals, so HotelLobby reads Hotel Lobby
        [SerializeField] string locationName;

        void OnEnable() => travel.Arrived += OnArrived;

        void OnDisable() => travel.Arrived -= OnArrived;

        // thumbnail may be null; the slot then shows no picture
        public bool Save(string slot, Texture2D thumbnail)
        {
            string sceneName = gameObject.scene.name;
            string location = string.IsNullOrWhiteSpace(locationName) ? SplitWords(sceneName) : locationName;
            bool saved = SaveSystem.Save(sceneName, location, slot);
            if (!saved) return false;
            if (thumbnail != null) SaveThumbnail.Write(slot, thumbnail);
            // the HUD holds it until it's visible again, so a save from the pause menu shows it on resume
            Notifications.Post(GameplayStrings.Get("notify.game_saved"));
            return true;
        }

        // a space before a capital that follows a lowercase letter or digit; runs of capitals like "HUD" stay together
        static string SplitWords(string name)
        {
            var words = new System.Text.StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && char.IsLetterOrDigit(name[i - 1]) && !char.IsUpper(name[i - 1])) words.Append(' ');
                words.Append(name[i]);
            }
            return words.ToString();
        }

        // door destinations are hand-placed safe spots, so arriving is always a good moment to save
        async void OnArrived()
        {
            // the data now, at the exact spot; Arrived fires while the screen is still black, so the picture has to wait
            if (!Save(SaveSlots.Autosave, null)) return;
            try
            {
                while (travel.IsTraveling) await Awaitable.NextFrameAsync(destroyCancellationToken);
                var thumbnail = await SaveThumbnail.CaptureAsync();
                SaveThumbnail.Write(SaveSlots.Autosave, thumbnail);
                Destroy(thumbnail);
            }
            // leaving the scene or Play mode mid-fade just skips the picture
            catch (OperationCanceledException) { }
        }
    }
}
