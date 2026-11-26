using UnityEngine.Localization.Settings;

namespace Saga.Gameplay
{
    // the few strings Gameplay produces itself (toasts, slot names); Saga.UI has its own way in, and neither assembly can see the other
    public static class GameplayStrings
    {
        public const string Table = "SagaUI";

        public static string Get(string key) => LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);

        public static string Get(string key, params object[] arguments) => LocalizationSettings.StringDatabase.GetLocalizedString(Table, key, arguments);
    }
}
