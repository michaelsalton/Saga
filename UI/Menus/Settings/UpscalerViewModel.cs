using System;
using System.Collections.Generic;
using Saga.Gameplay;
using Unity.Properties;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // the stepper lists only the upscalers this machine runs, so its index and the saved Upscalers id stop lining up; this translates between them
    public class UpscalerViewModel : INotifyBindablePropertyChanged
    {
        // SagaUI keys, indexed by Upscalers id
        static readonly string[] NameKeys =
        {
            "graphics.upscaler_bilinear",
            "graphics.upscaler_fsr1",
            "graphics.upscaler_stp",
            "graphics.upscaler_fsr2",
            "graphics.upscaler_dlss",
        };

        readonly GameSettings settings;
        // Upscalers ids in stepper order
        readonly List<int> offered = new();

        public event EventHandler<BindablePropertyChangedEventArgs> propertyChanged;

        // built once, so the names stay in the language the game started in until the next launch
        [CreateProperty]
        public List<string> Choices { get; } = new();

        // a saved choice this machine can't run shows as what actually runs instead
        [CreateProperty]
        public int Index
        {
            get => Math.Max(0, offered.IndexOf(Upscalers.Resolve(settings.Upscaler)));
            set => settings.Upscaler = offered[value];
        }

        public UpscalerViewModel(GameSettings settings)
        {
            this.settings = settings;
            for (int id = 0; id < Upscalers.Count; id++)
            {
                if (!Upscalers.IsAvailable(id)) continue;
                offered.Add(id);
                Choices.Add(UIStrings.Get(NameKeys[id]));
            }
            // Reset and Confirm change the setting from outside the stepper, which has to move to match
            settings.Changed += setting =>
            {
                if (setting == nameof(GameSettings.Upscaler)) propertyChanged?.Invoke(this, new BindablePropertyChangedEventArgs(nameof(Index)));
            };
        }
    }
}
