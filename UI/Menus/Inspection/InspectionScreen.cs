using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Saga.UI
{
    // holds a copy of an Inspectable up to the camera to be turned and zoomed; the scene is dark behind it so the object reads on its own
    public class InspectionScreen : UIScreen
    {
        public const string UssClassName = "inspection";
        public const string TitleUssClassName = UssClassName + "__title";
        public const string DescriptionUssClassName = UssClassName + "__description";
        public const string FoundUssClassName = UssClassName + "__found";
        public const string HintsUssClassName = UssClassName + "__hints";

        // high above wherever the player stands: nothing up there to shadow the object or wander into the frame
        const float StageHeight = 2000f;
        // degrees per pixel of mouse drag, and per second at full stick
        const float DragSensitivity = 0.3f;
        const float StickSpeed = 150f;
        const float StickDeadZone = 0.15f;
        const float MinZoom = 0.6f;
        const float MaxZoom = 1.6f;
        const float ZoomPerScrollNotch = 0.1f;
        const float ZoomPerSecond = 1f;
        // the object fills most of the screen height at zoom 1
        const float FrameMargin = 1.25f;
        static readonly Color Backdrop = new(0.02f, 0.02f, 0.025f, 1f);

        readonly Label titleLabel;
        readonly Label descriptionLabel;
        readonly Label foundLabel;

        Inspectable target;
        Camera gameCamera;
        Camera stageCamera;
        GameObject stage;
        Transform turntable;
        float radius;
        float zoom = 1f;
        bool revealed;
        IVisualElementScheduledItem ticker;

        public override bool BlursScene => false;

        public InspectionScreen() : base(CreateRoot())
        {
            titleLabel = Root.Q<Label>(className: TitleUssClassName);
            descriptionLabel = Root.Q<Label>(className: DescriptionUssClassName);
            foundLabel = Root.Q<Label>(className: FoundUssClassName);
            Root.Q<Label>(className: HintsUssClassName).text = UIStrings.Get("inspect.hints");
        }

        static VisualElement CreateRoot()
        {
            var root = new VisualElement();
            root.AddToClassList(UssClassName);
            foreach (string className in new[] { TitleUssClassName, DescriptionUssClassName, FoundUssClassName, HintsUssClassName })
            {
                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList(className);
                root.Add(label);
            }
            return root;
        }

        public void SetTarget(Inspectable inspectable) => target = inspectable;

        protected override void OnOpened()
        {
            SetText(titleLabel, target != null ? target.Title : null);
            SetText(descriptionLabel, target != null ? target.Description : null);
            foundLabel.style.display = DisplayStyle.None;
            // a note found on an earlier visit is already in the journal; turning it over again shouldn't announce it again
            revealed = target == null || target.HiddenNote == null || Journal.Contains(target.HiddenNote);
            zoom = 1f;
            BuildStage();
            ticker = Root.schedule.Execute(Tick).Every(0);
        }

        protected override void OnClosed()
        {
            ticker?.Pause();
            ticker = null;
            if (gameCamera != null) gameCamera.enabled = true;
            if (stage != null) Object.Destroy(stage);
            stage = null;
            stageCamera = null;
            turntable = null;
            gameCamera = null;
        }

        // a copy of the object's meshes, so the real one stays where it is with its colliders and scripts untouched
        void BuildStage()
        {
            gameCamera = Camera.main;
            if (target == null || gameCamera == null) return;
            var renderers = target.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) return;

            Transform source = target.transform;
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            radius = Mathf.Max(bounds.extents.magnitude, 0.01f);

            Vector3 stagePosition = gameCamera.transform.position + Vector3.up * StageHeight;
            stage = new GameObject("Inspection Stage");
            stage.transform.position = stagePosition;

            // turned by the player; starts as the object looked from where they stood, so picking it up doesn't flip it
            turntable = new GameObject("Turntable").transform;
            turntable.SetParent(stage.transform, false);
            turntable.rotation = Quaternion.Inverse(gameCamera.transform.rotation) * source.rotation;

            // the object's own frame, slid so the middle of its bounds sits on the turntable's axis
            var model = new GameObject("Model").transform;
            model.SetParent(turntable, false);
            model.localScale = source.lossyScale;
            Vector3 center = source.InverseTransformPoint(bounds.center);
            model.localPosition = -Vector3.Scale(center, source.lossyScale);
            foreach (var renderer in renderers) CopyRenderer(renderer, source, model);

            var cameraObject = new GameObject("Inspection Camera");
            cameraObject.transform.SetParent(stage.transform, false);
            stageCamera = cameraObject.AddComponent<Camera>();
            // the same pipeline settings as the game, so the object is graded and tonemapped like everything else
            stageCamera.CopyFrom(gameCamera);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(gameCamera.GetUniversalAdditionalCameraData()), stageCamera.GetUniversalAdditionalCameraData());
            stageCamera.clearFlags = CameraClearFlags.SolidColor;
            stageCamera.backgroundColor = Backdrop;
            stageCamera.nearClipPlane = Mathf.Max(0.005f, radius * 0.05f);
            stageCamera.farClipPlane = radius * 20f;
            PlaceCamera();

            // a key light over the camera's shoulder, so the object reads even at night or in the dark corner it was found in
            var key = new GameObject("Key Light").AddComponent<Light>();
            key.transform.SetParent(cameraObject.transform, false);
            key.transform.localPosition = new Vector3(-radius * 2f, radius * 2f, 0f);
            key.type = LightType.Point;
            key.range = radius * 12f;
            key.intensity = 2f;
            key.shadows = LightShadows.None;

            gameCamera.enabled = false;
        }

        static void CopyRenderer(MeshRenderer renderer, Transform source, Transform model)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;
            // the renderer's place in the object's own frame, without the object's position in the world
            Matrix4x4 local = source.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            var copy = new GameObject(renderer.name).transform;
            copy.SetParent(model, false);
            copy.localPosition = local.GetColumn(3);
            copy.localRotation = local.rotation;
            copy.localScale = local.lossyScale;
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var meshRenderer = copy.gameObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterials = renderer.sharedMaterials;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void PlaceCamera()
        {
            if (stageCamera == null) return;
            float halfFov = Mathf.Max(1f, stageCamera.fieldOfView) * 0.5f * Mathf.Deg2Rad;
            // far enough that a sphere around the object fits the height, then pulled in or out by zoom
            float distance = radius / Mathf.Sin(halfFov) * FrameMargin / zoom;
            stageCamera.transform.localPosition = new Vector3(0f, 0f, -distance);
            stageCamera.transform.localRotation = Quaternion.identity;
        }

        // device reads, like photo mode: turning an object is a direct, analogue thing the UI's navigation actions don't describe
        void Tick()
        {
            if (turntable == null || Stack?.Top != this) return;
            float deltaTime = Time.unscaledDeltaTime;
            Vector2 turn = Vector2.zero;
            float zoomChange = 0f;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed) turn += mouse.delta.ReadValue() * DragSensitivity;
                // one notch reports 120 on most platforms; only its sign is trusted
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f) zoomChange += Mathf.Sign(scroll) * ZoomPerScrollNotch;
            }
            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 stick = gamepad.leftStick.ReadValue() + gamepad.rightStick.ReadValue();
                if (stick.magnitude > StickDeadZone) turn += stick * (StickSpeed * deltaTime);
                zoomChange += (gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue()) * ZoomPerSecond * deltaTime;
            }

            // about the camera's axes, not the object's, so dragging right always spins it right however it's already turned
            turntable.rotation = Quaternion.AngleAxis(-turn.x, Vector3.up) * Quaternion.AngleAxis(turn.y, Vector3.right) * turntable.rotation;
            if (zoomChange != 0f)
            {
                zoom = Mathf.Clamp(zoom + zoomChange, MinZoom, MaxZoom);
                PlaceCamera();
            }
            CheckReveal();
        }

        void CheckReveal()
        {
            if (revealed || target == null) return;
            // the camera looks down +Z at the stage, so a side facing it points back along -Z
            Vector3 side = turntable.rotation * target.HiddenNoteSide;
            if (Vector3.Angle(side, Vector3.back) > target.RevealAngle) return;
            revealed = true;
            if (!target.RevealHiddenNote()) return;
            SetText(foundLabel, UIStrings.Get("inspect.found", target.HiddenNote.Title));
            UICueEvent.Send(Root, UICue.Notify);
        }

        static void SetText(Label label, string text)
        {
            label.text = text;
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
