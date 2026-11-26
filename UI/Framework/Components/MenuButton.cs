using UnityEngine.UIElements;

namespace Saga.UI
{
    [UxmlElement]
    public partial class MenuButton : Button
    {
        public const string UssClassName = "menu-button";

        // a back button sets this to Back in UXML, so it sounds like Esc instead of a confirm
        [UxmlAttribute]
        public UICue Cue { get; set; } = UICue.Submit;

        public MenuButton()
        {
            AddToClassList(UssClassName);
            AddToClassList(UIScreen.MenuItemClass);
            // subscribed first so it runs before a screen's Close() detaches this button and the cue has no panel to reach
            clicked += () => UICueEvent.Send(this, Cue);
        }
    }
}
