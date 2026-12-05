using System;
using Unity.Localization;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // Saga's menu text lives in the SagaUI string table; UXML binds to it directly, and this is the way in from code
    public static class UIStrings
    {
        public const string Table = "SagaUI";

        // a snapshot in the current language; text that has to follow a language change mid-screen should Bind instead
        public static string Get(string key) => LocalizationSettings.ResourceDatabase.GetLocalizedString(Table, key);

        // placeholders are {0}, {1}; an entry not marked Smart is formatted with string.Format
        public static string Get(string key, params object[] arguments) => LocalizationSettings.ResourceDatabase.GetLocalizedString(Table, key, args: arguments);

        // for keys built from data, e.g. an input action's name, where a missing entry should fall back instead of printing an error message as the text
        public static bool TryGet(string key, out string text)
        {
            text = null;
            // before Localization has picked a language there's no table to read, and the caller's fallback is better than an exception
            if (LocalizationSettings.SelectedLocale == null) return false;
            var table = LocalizationSettings.ResourceDatabase.GetTable(Table);
            var entry = table != null ? table.GetEntry<StringEntry>(key) : null;
            if (entry == null || string.IsNullOrEmpty(entry.Value)) return false;
            // through the database rather than entry.Value, so a Smart entry is formatted the same as everywhere else
            text = Get(key);
            return true;
        }

        // live: rewrites the property whenever the language changes, the same as a binding written in UXML
        public static void Bind(VisualElement element, string property, string key)
        {
            var localized = new LocalizedString();
            localized.SetReference(Table, key);
            element.SetBinding(property, localized);
        }

        // dates and numbers in the selected language's format; falls back to the machine's culture before a locale is chosen
        public static IFormatProvider Format => LocalizationSettings.SelectedLocale?.CultureInfo ?? System.Globalization.CultureInfo.CurrentCulture;
    }
}
