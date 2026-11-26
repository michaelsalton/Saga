using UnityEngine.UIElements;

namespace Saga.UI
{
    // shows the active device's binding for one action: button art when the glyph asset has it, a keycap with the key's name otherwise
    [UxmlElement]
    public partial class ControlHint : VisualElement
    {
        public const string UssClassName = "control-hint";
        public const string GlyphUssClassName = UssClassName + "__glyph";
        public const string KeycapUssClassName = UssClassName + "__keycap";

        readonly VisualElement glyph;
        readonly Label keycap;

        [UxmlAttribute]
        public string Action { get; set; }

        public ControlHint()
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.AddToClassList(GlyphUssClassName);
            keycap = new Label { pickingMode = PickingMode.Ignore };
            keycap.AddToClassList(KeycapUssClassName);
            Add(glyph);
            Add(keycap);
            // the event is static, so a hint left subscribed after its screen closes would never be freed
            RegisterCallback<AttachToPanelEvent>(_ => { ActiveInput.Changed += Refresh; Refresh(); });
            RegisterCallback<DetachFromPanelEvent>(_ => ActiveInput.Changed -= Refresh);
        }

        void Refresh()
        {
            var action = ActiveInput.Actions?.FindAction(Action);
            int bindingIndex = action != null ? ActiveInput.BindingIndex(action) : -1;
            var sprite = bindingIndex >= 0 ? ActiveInput.Glyph(action.bindings[bindingIndex].effectivePath) : null;

            if (sprite != null) glyph.style.backgroundImage = new StyleBackground(sprite);
            glyph.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;

            keycap.text = action != null && sprite == null ? ActiveInput.BindingText(action) : string.Empty;
            // an empty keycap would still draw its border as a blank box
            keycap.style.display = string.IsNullOrEmpty(keycap.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
