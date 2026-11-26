using UnityEngine.UIElements;

namespace Saga.UI
{
    // the row of screen-wide actions along the bottom of a menu: Reset, Confirm, Back
    [UxmlElement]
    public partial class MenuActions : VisualElement
    {
        public const string UssClassName = "menu__actions";

        public MenuActions()
        {
            AddToClassList(UssClassName);
        }
    }
}
