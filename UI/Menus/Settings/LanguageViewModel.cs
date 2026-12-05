using System;
using System.Collections.Generic;
using System.Globalization;
using Saga.Gameplay;
using Unity.Properties;
using Unity.Localization;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // the Language stepper: every locale the project's Localization settings list, each named in its own language so a player
    // stuck in one they can't read can still find theirs; translates between the stepper's index and the saved locale code
    public class LanguageViewModel : INotifyBindablePropertyChanged
    {
        readonly GameSettings settings;
        // in stepper order
        readonly List<Locale> locales = new();

        public event EventHandler<BindablePropertyChangedEventArgs> propertyChanged;

        [CreateProperty]
        public List<string> Choices { get; } = new();

        // an empty saved choice shows as whatever language the game is running in
        [CreateProperty]
        public int Index
        {
            get
            {
                var current = string.IsNullOrEmpty(settings.Language) ? LocalizationSettings.SelectedLocale : Find(settings.Language);
                return Math.Max(0, locales.IndexOf(current));
            }
            set
            {
                if (value >= 0 && value < locales.Count) settings.Language = locales[value].Identifier.Code;
            }
        }

        public LanguageViewModel(GameSettings settings)
        {
            this.settings = settings;
            // the locales are stored on the settings asset itself, so the list is there before Localization finishes initializing
            var available = LocalizationSettings.HasSettings ? LocalizationSettings.Instance.AvailableLocales : Array.Empty<Locale>();
            foreach (var locale in available)
            {
                // a locale switched off in the settings isn't offered, though its tables may still exist
                if (locale == null || !locale.Enabled) continue;
                locales.Add(locale);
                Choices.Add(NativeName(locale));
            }
            // Reset, Back and Discard change the language from outside the stepper, which has to move to match
            settings.Changed += setting =>
            {
                if (setting == nameof(GameSettings.Language)) propertyChanged?.Invoke(this, new BindablePropertyChangedEventArgs(nameof(Index)));
            };
        }

        Locale Find(string code) => locales.Find(locale => locale.Identifier.Code == code);

        // "Français", "Deutsch", "English (United States)": the culture's own name, capitalised; the locale asset's name when there's no culture for it
        static string NativeName(Locale locale)
        {
            CultureInfo culture = locale.CultureInfo;
            string name = culture != null && !string.IsNullOrEmpty(culture.NativeName) ? culture.NativeName : locale.LocaleName;
            if (string.IsNullOrEmpty(name)) return locale.Identifier.Code;
            var textInfo = (culture ?? CultureInfo.InvariantCulture).TextInfo;
            return textInfo.ToUpper(name[0]) + name.Substring(1);
        }
    }
}
