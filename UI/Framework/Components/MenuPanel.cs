using Unity.Properties;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [UxmlElement]
    public partial class MenuPanel : VisualElement
    {
        public const string UssClassName = "menu";
        public const string BodyUssClassName = UssClassName + "__panel";
        public const string TitleUssClassName = UssClassName + "__title";
        // set once an info panel exists: the menu lays out as a row, info panel then body
        public const string WithInfoUssClassName = UssClassName + "--with-info";

        readonly VisualElement body;
        readonly Label titleLabel;
        // made on the first focus of an item with something to explain, so menus without descriptions keep their layout untouched
        ItemInfoPanel info;

        // UXML children land in the panel body, under the title, instead of beside the scrim
        public override VisualElement contentContainer => body;

        // CreateProperty makes it a binding target, so a LocalizedString in UXML can write it
        [UxmlAttribute, CreateProperty]
        public string Title
        {
            get => titleLabel.text;
            set => titleLabel.text = value;
        }

        public MenuPanel()
        {
            AddToClassList(UssClassName);
            // the panel keeps clear of notches and the far edges of very wide screens; the screen behind it still fills everything
            AddToClassList(SafeArea.UssClassName);
            body = new VisualElement();
            body.AddToClassList(BodyUssClassName);
            hierarchy.Add(body);
            titleLabel = new Label();
            titleLabel.AddToClassList(TitleUssClassName);
            body.Add(titleLabel);
            // hover moves focus too, so this follows the mouse as well as the gamepad
            RegisterCallback<FocusInEvent>(OnFocusIn);
            // focus leaving the menu, e.g. back to the settings categories beside it, leaves nothing to describe
            RegisterCallback<FocusOutEvent>(OnFocusOut);
        }

        void OnFocusIn(FocusInEvent focusEvent)
        {
            var item = FindDescribedItem(focusEvent.target as VisualElement);
            if (info == null)
            {
                if (!ItemInfoPanel.HasContent(item)) return;
                info = new ItemInfoPanel();
                // first in the row, so it sits on the side away from the menu's screen edge: right of the menu under .menus-left, which reverses the row, left of it otherwise
                hierarchy.Insert(0, info);
                AddToClassList(WithInfoUssClassName);
            }
            info.Show(item);
        }

        void OnFocusOut(FocusOutEvent focusEvent)
        {
            if (focusEvent.relatedTarget is VisualElement next && Contains(next)) return;
            ClearInfo();
        }

        // empties the info panel, e.g. when a settings page opens with nothing selected yet
        public void ClearInfo() => info?.Show(null);

        IDescribedItem FindDescribedItem(VisualElement element)
        {
            for (; element != null && element != this; element = element.hierarchy.parent)
                if (element is IDescribedItem item) return item;
            return null;
        }
    }
}
