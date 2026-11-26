using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // Saga's menu text lives in the SagaUI string table; UXML binds to it directly, and this is the way in from code
    public static class UIStrings
    {
        public const string Table = "SagaUI";

        // before the first scene, so the first menu reads loaded tables instead of drawing empty labels for a frame
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void WaitForLocalization()
        {
#if !UNITY_WEBGL
            // loads the selected locale and every table marked Preload; WebGL can't block on a load, so there the bindings fill in a frame late instead
            var initialization = LocalizationSettings.InitializationOperation;
            if (!initialization.IsDone) initialization.WaitForCompletion();
#endif
        }

        // a snapshot in the current language; text that has to follow a language change mid-screen should Bind instead
        public static string Get(string key) => LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);

        // placeholders are {0}, {1}; an entry not marked Smart is formatted with string.Format
        public static string Get(string key, params object[] arguments) => LocalizationSettings.StringDatabase.GetLocalizedString(Table, key, arguments);

        // for keys built from data, e.g. an input action's name, where a missing entry should fall back instead of printing an error message as the text
        public static bool TryGet(string key, out string text)
        {
            text = null;
            var table = LocalizationSettings.StringDatabase.GetTable(Table);
            var entry = table != null ? table.GetEntry(key) : null;
            if (entry == null || string.IsNullOrEmpty(entry.Value)) return false;
            text = entry.GetLocalizedString();
            return true;
        }

        // live: rewrites the property whenever the language changes, the same as a binding written in UXML
        public static void Bind(VisualElement element, string property, string key) =>
            element.SetBinding(property, new LocalizedString(Table, key));

        // dates and numbers in the selected language's format; falls back to the machine's culture before a locale is chosen
        public static IFormatProvider Format => LocalizationSettings.SelectedLocale?.Formatter ?? System.Globalization.CultureInfo.CurrentCulture;
    }
}
