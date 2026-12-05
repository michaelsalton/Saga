using Saga.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class InteractionPromptHud : MonoBehaviour
    {
        // a class toggle instead of display, so the USS opacity transition can fade it
        const string VisibleClass = "interaction-prompt--visible";
        const string CollectedClass = "interaction-prompt--collected";

        [SerializeField] UIRoot uiRoot;
        [SerializeField] Interactor interactor;
        [SerializeField] VisualTreeAsset promptTemplate;

        VisualElement root;
        VisualElement prompt;
        Label verbLabel;

        void Awake()
        {
            // a prefab can't hold a reference to the scene's player, so an empty field finds it instead
            if (interactor == null) interactor = FindAnyObjectByType<Interactor>();
            if (interactor == null)
            {
                Debug.LogWarning("[InteractionPromptHud] No Interactor in the scene; prompts are off.", this);
                enabled = false;
                return;
            }
            root = promptTemplate.Instantiate();
            // a TemplateContainer has no size of its own; the layer class stretches it over the screen
            root.AddToClassList("layer");
            root.pickingMode = PickingMode.Ignore;
            prompt = root.Q(className: "interaction-prompt");
            verbLabel = root.Q<Label>("verb");
            uiRoot.Hud.Add(root, withinSafeArea: true);
        }

        // null when Awake found no player and stopped before building the prompt
        void OnDestroy()
        {
            if (root != null) uiRoot.Hud.Remove(root);
        }

        void OnEnable() => interactor.FocusChanged += OnFocusChanged;

        void OnDisable() => interactor.FocusChanged -= OnFocusChanged;

        void OnFocusChanged(IInteractable target) => prompt.EnableInClassList(VisibleClass, target != null);

        void LateUpdate()
        {
            var focused = interactor.Focused;
            // keeps the last look, so a prompt fading out doesn't change colour mid-fade
            if (focused == null) return;
            // polled, not evented: a door's verb flips on use while focus stays on the same door
            verbLabel.text = focused.Prompt;
            // polled for the same reason: collecting a note flips this while focus stays on it
            prompt.EnableInClassList(CollectedClass, focused is ICollectible collectible && collectible.IsCollected);
        }
    }
}
