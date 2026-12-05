using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // keeps menus and HUD text where the player can see and read them: inside the display's safe area (notches, rounded corners, TV overscan),
    // and on very wide monitors, inside a centred band instead of out at the far edges
    public static class SafeArea
    {
        // put on an element whose content must stay inside the safe area; it gets margins, so its own padding and background are left alone.
        // menu panels have it; a full-screen background or fade shouldn't, or it would leave bars
        public const string UssClassName = "safe-area";

        // left, top, right, bottom in panel units
        public static void ApplyMargins(VisualElement root, Vector4 insets)
        {
            if (root.ClassListContains(UssClassName)) SetMargins(root, insets);
            root.Query(className: UssClassName).ForEach(element => SetMargins(element, insets));
        }

        // for an absolutely positioned container that stretches over the screen, pulled in to the safe area instead
        public static void ApplyOffsets(VisualElement element, Vector4 insets)
        {
            element.style.left = insets.x;
            element.style.top = insets.y;
            element.style.right = insets.z;
            element.style.bottom = insets.w;
        }

        // screen pixels to insets, before converting to panel units: the platform's safe rect, then narrowed to maxAspect (width / height) if wider; 0 means no limit
        public static Vector4 ScreenInsets(float maxAspect)
        {
            Rect safe = Screen.safeArea;
            float left = safe.xMin;
            float right = Screen.width - safe.xMax;
            // Screen.safeArea counts up from the bottom; the panel counts down from the top
            float top = Screen.height - safe.yMax;
            float bottom = safe.yMin;
            if (maxAspect > 0f && safe.height > 0f)
            {
                float extra = safe.width - safe.height * maxAspect;
                if (extra > 0f)
                {
                    left += extra * 0.5f;
                    right += extra * 0.5f;
                }
            }
            return new Vector4(left, top, right, bottom);
        }

        static void SetMargins(VisualElement element, Vector4 insets)
        {
            element.style.marginLeft = insets.x;
            element.style.marginTop = insets.y;
            element.style.marginRight = insets.z;
            element.style.marginBottom = insets.w;
        }
    }
}
