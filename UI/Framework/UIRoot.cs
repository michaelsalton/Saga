using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // which screen edge menu panels sit against
    public enum MenuSide { Right, Left }

    [RequireComponent(typeof(PanelRenderer))]
    [DisallowMultipleComponent]
    public class UIRoot : MonoBehaviour
    {
        // exists before OnEnable so other scripts can subscribe in their own OnEnable
        public ScreenStack Screens { get; } = new();
        public HudLayer Hud { get; } = new();

        // UXML can't reference an asset, so control hints look their actions up in this one
        [SerializeField] InputActionAsset controls;
        // button art for those hints; without it every hint draws as a text keycap
        [SerializeField] ControlGlyphs glyphs;
        // per UI, not per screen: every menu this root opens follows it, sub-menus like Settings included; the info panel beside a menu takes the other side
        [Tooltip("Screen edge every menu opened on this UI sits against, including sub-menus like Settings. Setting descriptions appear on the opposite side.")]
        [SerializeField] MenuSide menuSide = MenuSide.Left;
        [Tooltip("Widest the menus and HUD text spread, as width / height. On a wider monitor they keep to a centred band of this shape instead of the far edges; backgrounds still fill the screen. 0 for no limit.")]
        [SerializeField] float maxContentAspect = 21f / 9f;

        // on the screen layer, where Components.uss mirrors every .menu panel to the left edge
        public const string MenusLeftClass = "menus-left";

        PanelRenderer panelRenderer;
        VisualElement screenLayer;
        PanelSettings runtimePanelSettings;
        Vector2Int authoredReferenceResolution;
        float scale = 1f;
        int loadedVersion = -1;
        // what the insets were last worked out from; checked every frame, recomputed only when one changes
        Rect lastSafeRect;
        Vector2Int lastScreenSize;
        float lastPanelWidth;
        float lastMaxContentAspect;

        // multiplies the size of everything on the panel; only meaningful in Scale With Screen Size mode
        public float Scale
        {
            get => scale;
            set
            {
                scale = Mathf.Max(0.1f, value);
                if (runtimePanelSettings == null) return;
                // the scaler zooms by screen / reference, so a smaller reference resolution makes everything bigger
                Vector2 reference = new Vector2(authoredReferenceResolution.x, authoredReferenceResolution.y) / scale;
                runtimePanelSettings.referenceResolution = Vector2Int.RoundToInt(reference);
            }
        }

        void Awake()
        {
            panelRenderer = GetComponent<PanelRenderer>();
            if (controls != null) ActiveInput.SetActions(controls);
            if (glyphs != null) ActiveInput.SetGlyphs(glyphs);
            if (panelRenderer.panelSettings == null) return;
            // the asset is project data; runtime changes like Scale go to a copy so Play mode never saves them into it
            runtimePanelSettings = Instantiate(panelRenderer.panelSettings);
            authoredReferenceResolution = runtimePanelSettings.referenceResolution;
            panelRenderer.panelSettings = runtimePanelSettings;
        }

        void OnDestroy()
        {
            if (runtimePanelSettings != null) Destroy(runtimePanelSettings);
        }

        void OnEnable()
        {
            panelRenderer.RegisterUIReloadCallback(OnUIReload);
            Screens.BlockingChanged += OnBlockingChanged;
            // the stack may have changed while this was disabled and not listening
            Hud.Hidden = Screens.IsBlocking;
            HudLayer.Active.Add(Hud);
        }

        void OnDisable()
        {
            panelRenderer.UnregisterUIReloadCallback(OnUIReload);
            Screens.BlockingChanged -= OnBlockingChanged;
            HudLayer.Active.Remove(Hud);
        }

        // a window resize, a rotation, a UI Scale change or a monitor swap can each move the safe area, and none of them says so
        void LateUpdate()
        {
            if (screenLayer == null) return;
            float panelWidth = screenLayer.layout.width;
            if (float.IsNaN(panelWidth) || panelWidth <= 0f || Screen.width <= 0) return;
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            if (Screen.safeArea == lastSafeRect && screenSize == lastScreenSize && panelWidth == lastPanelWidth && maxContentAspect == lastMaxContentAspect) return;
            lastSafeRect = Screen.safeArea;
            lastScreenSize = screenSize;
            lastPanelWidth = panelWidth;
            lastMaxContentAspect = maxContentAspect;
            // the layer spans the screen, so its width over the screen's is the panel's scale, whatever the scale mode
            Vector4 insets = SafeArea.ScreenInsets(maxContentAspect) * (panelWidth / Screen.width);
            Screens.SafeInsets = insets;
            Hud.SafeInsets = insets;
        }

        // prompts and dots behind a menu would point at things the player can't use right now
        void OnBlockingChanged(bool blocking) => Hud.Hidden = blocking;

        void OnUIReload(PanelRenderer _, VisualElement root, int version)
        {
            // a disable/enable cycle keeps the same tree and version; only a real rebuild needs new layers
            if (version == loadedVersion) return;
            loadedVersion = version;
            Hud.AttachLayer(root.Q("hud-layer"));
            screenLayer = root.Q("screen-layer");
            // a refused press shakes whatever refused it, e.g. a slider already at its end, so it's seen as well as heard
            root.RegisterCallback<UICueEvent>(cueEvent =>
            {
                if (cueEvent.Cue == UICue.Denied && cueEvent.target is VisualElement refused) Motion.Shake(refused);
            });
            // the new layers have no insets yet; next LateUpdate works them out again
            lastPanelWidth = 0f;
            Screens.AttachLayer(screenLayer);
            ApplyMenuSide();
        }

        public MenuSide MenuSide
        {
            get => menuSide;
            set
            {
                menuSide = value;
                ApplyMenuSide();
            }
        }

        // a rebuilt panel gets a fresh layer without the class, so this runs on every reload as well as on change
        void ApplyMenuSide() => screenLayer?.EnableInClassList(MenusLeftClass, menuSide == MenuSide.Left);

        // flipping it in the Inspector during Play mode moves the open menus straight away
        void OnValidate() => ApplyMenuSide();
    }
}
