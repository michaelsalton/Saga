using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class HudLayer
    {
        // every HUD on an enabled UIRoot, for code that has to hide all of them without holding a reference, e.g. a screenshot
        public static readonly List<HudLayer> Active = new();

        readonly List<VisualElement> elements = new();
        VisualElement layer;
        bool hidden;
        bool hiddenForCapture;

        // with domain reload off, last session's destroyed roots would still be listed
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        // one switch for the whole HUD, so no element has to know about menus
        public bool Hidden
        {
            get => hidden;
            set
            {
                hidden = value;
                ApplyVisibility();
            }
        }

        // a separate reason to hide, so a screenshot ending doesn't show a HUD a menu had hidden, or the other way round
        public bool HiddenForCapture
        {
            get => hiddenForCapture;
            set
            {
                hiddenForCapture = value;
                ApplyVisibility();
            }
        }

        public void AttachLayer(VisualElement layerElement)
        {
            layer = layerElement;
            // a live reload throws the old layer away; carry the HUD over to the new one
            foreach (var element in elements) layer.Add(element);
            // a fresh layer comes back visible, which would show the HUD under a menu that opened before the panel loaded
            ApplyVisibility();
        }

        // safe before the layer exists; the element is parented when the panel first loads
        public void Add(VisualElement element)
        {
            elements.Add(element);
            layer?.Add(element);
        }

        public void Remove(VisualElement element)
        {
            elements.Remove(element);
            element.RemoveFromHierarchy();
        }

        // display rather than opacity: a hidden layer also drops out of layout and the draw
        void ApplyVisibility()
        {
            if (layer != null) layer.style.display = hidden || hiddenForCapture ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
