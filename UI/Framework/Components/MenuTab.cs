using Unity.Properties;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [UxmlElement]
    public partial class MenuTab : VisualElement
    {
        public const string UssClassName = "menu-tab";

        string label;

        // the button MenuTabs made for this tab; null until the tabs attach to a panel
        internal Button Header { get; set; }

        // the header text; a localized binding writes it after the header exists, so the header is updated here too
        [UxmlAttribute, CreateProperty]
        public string Label
        {
            get => label;
            set
            {
                label = value;
                if (Header != null) Header.text = GetFirstAncestorOfType<MenuTabs>()?.FormatLabel(value) ?? value;
            }
        }

        public MenuTab() => AddToClassList(UssClassName);
    }
}
