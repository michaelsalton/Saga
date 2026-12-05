using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class HudLayer
    {
        // every HUD on an enabled UIRoot, for code that has to hide all of them without holding a reference, e.g. a screenshot
        public static readonly List<HudLayer> Active = new();

        readonly List<VisualElement> elements = new();
        // stretched over the layer but pulled in to the safe area; text and prompts go in here, full-screen effects and world markers don't
        VisualElement safeArea;
        // left, top, right, bottom in panel units, kept so a container made later starts with them
        Vector4 safeInsets;

        // made on first use, never in a constructor: UIRoot builds this as a field initializer, which Unity may run off the main thread while
        // loading the scene, and a VisualElement created there throws, leaving UIRoot.Hud null
        VisualElement SafeAreaContainer
        {
            get
            {
                if (safeArea != null) return safeArea;
                safeArea = new VisualElement { name = "hud-safe-area", pickingMode = PickingMode.Ignore };
                safeArea.AddToClassList("layer");
                SafeArea.ApplyOffsets(safeArea, safeInsets);
                return safeArea;
            }
        }
        VisualElement layer;
        bool hidden;
        bool hiddenForCapture;

        // with domain reload off, last session's destroyed roots would still be listed
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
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

        // left, top, right, bottom in panel units; UIRoot keeps it in step with the display
        public Vector4 SafeInsets
        {
            set
            {
                safeInsets = value;
                if (safeArea != null) SafeArea.ApplyOffsets(safeArea, value);
            }
        }

        public void AttachLayer(VisualElement layerElement)
        {
            layer = layerElement;
            // first, so it sits under anything added straight to the layer, e.g. the screen fade
            layer.Insert(0, SafeAreaContainer);
            // a live reload throws the old layer away; carry the HUD over to the new one
            foreach (var element in elements)
            {
                if (element.hierarchy.parent != safeArea) layer.Add(element);
            }
            // a fresh layer comes back visible, which would show the HUD under a menu that opened before the panel loaded
            ApplyVisibility();
        }

        // safe before the layer exists; the element is parented when the panel first loads.
        // withinSafeArea for anything the player reads, like toasts and captions; leave it off for full-screen effects and markers placed over the world
        public void Add(VisualElement element, bool withinSafeArea = false)
        {
            elements.Add(element);
            if (withinSafeArea) SafeAreaContainer.Add(element);
            else layer?.Add(element);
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
