using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class InteractionMarkerHud : MonoBehaviour
    {
        const string DotClass = "interaction-marker";
        const string CollectedDotClass = "interaction-marker--collected";

        [SerializeField] UIRoot uiRoot;
        [SerializeField] Interactor interactor;
        // measured from the eye to the nearest part of the object's colliders
        [Range(1f, 20f)]
        [SerializeField] float showDistance = 6f;
        // metres inside showDistance over which the dot fades in, so it doesn't pop at the threshold
        [Range(0.1f, 5f)]
        [SerializeField] float fadeBand = 1f;

        readonly List<VisualElement> dots = new();
        VisualElement layer;
        Transform cachedView;
        Camera viewCamera;

        void Awake()
        {
            // a prefab can't hold a reference to the scene's player, so an empty field finds it instead
            if (interactor == null) interactor = FindAnyObjectByType<Interactor>();
            if (interactor == null)
            {
                Debug.LogWarning("[InteractionMarkerHud] No Interactor in the scene; markers are off.", this);
                enabled = false;
                return;
            }
            layer = new VisualElement { pickingMode = PickingMode.Ignore };
            // stretches over the screen so panel coordinates map onto it one to one
            layer.AddToClassList("layer");
            uiRoot.Hud.Add(layer);
        }

        // null when Awake found no player and stopped before building the layer
        void OnDestroy()
        {
            if (layer != null) uiRoot.Hud.Remove(layer);
        }

        void OnDisable() => HideFrom(0);

        // after every Update, so FirstPersonLook has placed the camera for this frame
        void LateUpdate()
        {
            Camera camera = ResolveCamera();
            if (camera == null || layer.panel == null || !interactor.isActiveAndEnabled)
            {
                HideFrom(0);
                return;
            }

            Transform view = camera.transform;
            int shown = 0;
            foreach (var marker in InteractionMarker.Active)
            {
                // beacon-style markers are drawn in the world by InteractionBeacons
                if (marker.Style == InteractionMarker.MarkerStyle.Beacon) continue;
                // the prompt takes over for whatever the interactor has focused
                if (ReferenceEquals(marker.Interactable, interactor.Focused)) continue;
                Bounds bounds = marker.Bounds;
                // every point on the eye-to-centre ray projects to the same pixel, so the centre reads as in front
                Vector3 world = bounds.center;
                // nearest part of the object, matching how Interactor measures reach
                float distance = Vector3.Distance(view.position, bounds.ClosestPoint(view.position));
                if (distance > showDistance) continue;
                // the projection divides by depth, so points behind the eye land mirrored on screen
                if (Vector3.Dot(world - view.position, view.forward) <= 0f) continue;
                if (!interactor.InSight(view.position, world, marker.Interactable)) continue;

                // handles the bottom-left to top-left flip and the panel's scale
                Vector2 panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, world, camera);
                VisualElement dot = GetDot(shown++);
                // translate skips layout; left/top would relayout every frame
                dot.style.translate = new Translate(panelPosition.x, panelPosition.y);
                dot.style.opacity = Mathf.Clamp01((showDistance - distance) / fadeBand);
                // dots are pooled and reassigned each frame, so the class has to be set both ways every time
                dot.EnableInClassList(CollectedDotClass, marker.Interactable is ICollectible collectible && collectible.IsCollected);
            }
            HideFrom(shown);
        }

        // the view is handed over at runtime by CameraModeController, so it can change under us
        Camera ResolveCamera()
        {
            Transform view = interactor.View;
            if (view != cachedView)
            {
                cachedView = view;
                viewCamera = view != null ? view.GetComponent<Camera>() : null;
            }
            return viewCamera;
        }

        VisualElement GetDot(int index)
        {
            if (index == dots.Count)
            {
                var created = new VisualElement { pickingMode = PickingMode.Ignore };
                created.AddToClassList(DotClass);
                layer.Add(created);
                dots.Add(created);
            }
            VisualElement dot = dots[index];
            dot.style.display = DisplayStyle.Flex;
            return dot;
        }

        void HideFrom(int index)
        {
            for (int i = index; i < dots.Count; i++)
            {
                // off the panel, e.g. while it's torn down on a scene change or rebuilt by a live reload, a dot draws nothing anyway,
                // and its style can't be set: the panel has already released the layout data styles are written through
                if (dots[i].panel == null) continue;
                dots[i].style.display = DisplayStyle.None;
            }
        }
    }
}
