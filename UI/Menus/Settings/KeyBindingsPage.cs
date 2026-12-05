using Saga.Gameplay;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // lists the Player map's buttons for one device, and rebinds the one picked
    public class KeyBindingsPage : SettingsPage
    {
        const string MapName = "Player";
        // the menu keys stay put: the UI map mirrors them, and Escape / Start is what cancels a rebind
        static readonly HashSet<string> FixedActions = new() { "Pause", "GameMenu" };

        readonly GameSettings settings;
        readonly InputActionAsset controls;
        readonly InputKind device;
        readonly ScrollView list;
        readonly List<KeyBindingRow> rows = new();
        InputActionRebindingExtensions.RebindingOperation rebind;

        // takes the middle over from the keyboard-or-gamepad menu it was opened from, rather than sitting beside it
        public override bool KeepsScreenBelowShown => false;

        // the keyboard-or-gamepad menu it came from is hidden, so focus has nowhere to stay: it lands on the first binding
        protected override Focusable DefaultFocus => Root.Q(className: DefaultFocusClass);

        // titleKey: an entry in the SagaUI table, bound so the title follows a language change
        public KeyBindingsPage(VisualTreeAsset template, GameSettings settings, InputActionAsset controls, InputKind device, string titleKey)
            : base(template, settings, settings, _ => settings.BindingOverrides = ResetDevice(controls, device))
        {
            this.settings = settings;
            this.controls = controls;
            this.device = device;
            list = Root.Q<ScrollView>("bindings");
            UIStrings.Bind(Root.Q<MenuPanel>(), nameof(MenuPanel.Title), titleKey);
            // a gamepad moves focus without moving the view, so the view has to follow focus
            list.RegisterCallback<FocusInEvent>(focusEvent =>
            {
                if (focusEvent.target is VisualElement focused) list.ScrollTo(focused);
            });

            // built with the menu, so the saved bindings are live before gameplay reads its first input
            ApplyStoredOverrides();
            // kept for the page's lifetime: Reset changes the setting, and the asset has to follow
            settings.Changed += OnSettingChanged;
        }

        // the page's own cancel key may be on the other device, so UI Cancel is the way out that always works
        public override bool HandleBack()
        {
            if (rebind != null)
            {
                rebind.Cancel();
                UICueEvent.Send(Root, UICue.Back);
                return true;
            }
            // a row mid-capture keeps Back for itself
            return IsCapturingInput || base.HandleBack();
        }

        public override bool IsCapturingInput => rebind != null || rows.Exists(row => row.IsCapturing);

        protected override void OnOpened()
        {
            BuildRows();
            base.OnOpened();
        }

        protected override void OnClosed()
        {
            rebind?.Cancel();
            base.OnClosed();
        }

        void OnSettingChanged(string setting)
        {
            if (setting != nameof(GameSettings.BindingOverrides)) return;
            ApplyStoredOverrides();
            RefreshLabels();
        }

        void ApplyStoredOverrides()
        {
            string stored = settings.BindingOverrides ?? string.Empty;
            if (stored == CurrentOverrides(controls)) return;
            controls.RemoveAllBindingOverrides();
            if (stored.Length > 0) controls.LoadBindingOverridesFromJson(stored);
            ActiveInput.RefreshBindings();
        }

        // one override string covers both devices, so Reset clears this page's bindings and keeps the other page's
        static string ResetDevice(InputActionAsset controls, InputKind device)
        {
            var map = controls.FindActionMap(MapName);
            if (map == null) return CurrentOverrides(controls);
            foreach (var action in map.actions)
            {
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    if (IsForDevice(action.bindings[i].path, device)) action.RemoveBindingOverride(i);
                }
            }
            // the asset already matches, so OnSettingChanged won't reload it, and the hints still need telling
            ActiveInput.RefreshBindings();
            return CurrentOverrides(controls);
        }

        // empty when nothing is overridden, so the defaults compare equal to a page that rebinds and rebinds back
        static string CurrentOverrides(InputActionAsset controls) =>
            controls.bindings.Any(binding => !string.IsNullOrEmpty(binding.overridePath)) ? controls.SaveBindingOverridesAsJson() : string.Empty;

        void BuildRows()
        {
            list.Clear();
            rows.Clear();
            var map = controls.FindActionMap(MapName);
            if (map == null) return;

            foreach (var action in map.actions)
            {
                if (FixedActions.Contains(action.name)) continue;
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var binding = action.bindings[i];
                    if (binding.isComposite || !IsForDevice(binding.path, device)) continue;
                    // a lone stick or mouse delta isn't a key; composite parts are, whatever the action's type
                    if (!binding.isPartOfComposite && action.type != InputActionType.Button) continue;
                    AddRow(action, i, RowLabel(action, binding));
                }
            }
            if (rows.Count > 0) rows[0].AddToClassList(UIScreen.DefaultFocusClass);
            RefreshLabels();
        }

        void AddRow(InputAction action, int bindingIndex, string label)
        {
            var row = new KeyBindingRow(label)
            {
                BoundAction = action,
                BindingIndex = bindingIndex,
                ListeningText = UIStrings.Get(device == InputKind.Gamepad ? "bindings.press_button" : "bindings.press_key"),
            };
            // rows are built after UIScreen wires hover-to-focus, so each needs its own
            RegisterMenuItem(row);
            row.Activated += StartRebind;
            rows.Add(row);
            list.Add(row);
        }

        void RefreshLabels()
        {
            foreach (var row in rows) row.SetValueWithoutNotify(row.BoundAction.GetBindingDisplayString(row.BindingIndex));
        }

        void StartRebind(KeyBindingRow row)
        {
            if (rebind != null) return;
            var action = row.BoundAction;
            string previousPath = action.bindings[row.BindingIndex].effectivePath;
            // the Input System refuses to rebind a live action; in menus Player is already suspended, this is for safety
            bool wasEnabled = action.enabled;
            action.Disable();
            row.Listening = true;

            bool gamepad = device == InputKind.Gamepad;
            rebind = action.PerformInteractiveRebinding(row.BindingIndex)
                .WithExpectedControlType("Button")
                .WithCancelingThrough(gamepad ? "<Gamepad>/start" : "<Keyboard>/escape")
                // a keyboard row stays on keyboard and mouse, a gamepad row on the gamepad
                .WithControlsHavingToMatchPath(gamepad ? "<Gamepad>" : "<Keyboard>")
                .WithControlsHavingToMatchPath(gamepad ? "<Gamepad>" : "<Mouse>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Pointer>/press")
                // the chosen press is swallowed, so it doesn't also navigate, submit or click
                .WithMatchingEventsBeingSuppressed()
                // pads can actuate several controls at once; a short wait picks the strongest
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(_ => FinishRebind(row, previousPath, wasEnabled, completed: true))
                .OnCancel(_ => FinishRebind(row, previousPath, wasEnabled, completed: false))
                .Start();
        }

        void FinishRebind(KeyBindingRow row, string previousPath, bool wasEnabled, bool completed)
        {
            rebind.Dispose();
            rebind = null;
            if (wasEnabled) row.BoundAction.Enable();
            row.Listening = false;

            if (completed)
            {
                SwapDuplicate(row, previousPath);
                ClearRedundantOverride(row.BoundAction, row.BindingIndex);
                settings.BindingOverrides = CurrentOverrides(controls);
                ActiveInput.RefreshBindings();
            }

            RefreshLabels();
        }

        // two actions on one key would fire together, so the other one takes this row's old key
        void SwapDuplicate(KeyBindingRow changed, string previousPath)
        {
            string newPath = changed.BoundAction.bindings[changed.BindingIndex].effectivePath;
            if (newPath == previousPath) return;
            foreach (var other in rows)
            {
                if (other == changed || other.BoundAction.bindings[other.BindingIndex].effectivePath != newPath) continue;
                other.BoundAction.ApplyBindingOverride(other.BindingIndex, previousPath);
                ClearRedundantOverride(other.BoundAction, other.BindingIndex);
            }
        }

        // an override back to the authored key is no override, so a round trip leaves the saved overrides empty
        static void ClearRedundantOverride(InputAction action, int bindingIndex)
        {
            var binding = action.bindings[bindingIndex];
            if (binding.overridePath != null && binding.overridePath == binding.path) action.RemoveBindingOverride(bindingIndex);
        }

        // grouped by the authored path, so a key rebound to a mouse button stays a keyboard-and-mouse row
        static bool IsForDevice(string path, InputKind device) =>
            device == InputKind.Gamepad ? path.StartsWith("<Gamepad>") : path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");

        // keyed by the action's name, so a game's own actions only need an action.<Name> entry to be translated
        static string RowLabel(InputAction action, InputBinding binding)
        {
            // an action the table doesn't list yet still gets a readable row: "GameMenu" reads as "Game Menu"
            string name = UIStrings.TryGet("action." + action.name, out string translated) ? translated : Regex.Replace(action.name, "(?<=[a-z])(?=[A-Z])", " ");
            if (!binding.isPartOfComposite) return name;
            // a walking player's 2D vector: up and down on the stick are forward and back
            string part = UIStrings.TryGet("bindings.part_" + binding.name, out string partName) ? partName : binding.name;
            // a format entry, so a language can put the part before the action
            return UIStrings.Get("bindings.composite_row", name, part);
        }
    }
}
