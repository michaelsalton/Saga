using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class ScreenFadeHud : MonoBehaviour
    {
        [SerializeField] UIRoot uiRoot;
        [SerializeField] PlayerTravel travel;

        VisualElement fade;
        float shownBlackness;

        void Awake()
        {
            // a prefab can't hold a reference to the scene's player, so an empty field finds it instead
            if (travel == null) travel = FindAnyObjectByType<PlayerTravel>();
            if (travel == null)
            {
                Debug.LogWarning("[ScreenFadeHud] No PlayerTravel in the scene; travel fades are off.", this);
                enabled = false;
                return;
            }
            fade = new VisualElement { pickingMode = PickingMode.Ignore };
            fade.AddToClassList("layer");
            fade.AddToClassList("screen-fade");
            uiRoot.Hud.Add(fade);
        }

        // null when Awake found no player and stopped before building the fade
        void OnDestroy()
        {
            if (fade != null) uiRoot.Hud.Remove(fade);
        }

        void LateUpdate()
        {
            float blackness = travel.Blackness;
            if (blackness == shownBlackness) return;
            // the HUD layer stacks by child order, so this re-tops itself over the prompt each time it starts
            if (shownBlackness == 0f) fade.BringToFront();
            shownBlackness = blackness;
            fade.style.opacity = blackness;
        }
    }
}
