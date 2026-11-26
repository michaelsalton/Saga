using System.Collections.Generic;
using Saga.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.DevTools
{
    // on the scene's screen stack, so GameplaySuspension pauses the game and turns the Player map off while typing
    public class ConsoleScreen : UIScreen
    {
        const int MaxOutputLines = 200;
        const int MaxHistory = 50;
        const char ToggleCharacter = '`';

        readonly ScrollView output;
        readonly TextField input;
        readonly List<string> history = new();
        // history.Count means "past the newest entry", where the field shows what's being typed
        int historyIndex;

        // drawn over whatever is open, so the console can be used from inside the pause menu without hiding it
        public override bool IsOverlay => true;
        public bool IsOpen { get; private set; }

        public ConsoleScreen() : base(Build())
        {
            output = Root.Q<ScrollView>("console-output");
            input = Root.Q<TextField>("console-input");
            // trickle-down: runs before the text input inside the field sees the key
            input.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            input.RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
            // Enter also arrives as Submit, which the UI cue player would hear as a button press
            input.RegisterCallback<NavigationSubmitEvent>(submitEvent => submitEvent.StopPropagation(), TrickleDown.TrickleDown);
        }

        static readonly Color TextColor = new(0.85f, 0.85f, 0.85f);

        public void Print(string text) => Print(text, TextColor);

        public void Print(string text, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            var line = new Label(text) { pickingMode = PickingMode.Ignore };
            line.style.whiteSpace = WhiteSpace.Normal;
            line.style.color = color;
            line.style.marginBottom = 2;
            output.Add(line);
            while (output.contentContainer.childCount > MaxOutputLines) output.contentContainer.RemoveAt(0);
            // the new line has no height until layout runs, so scrolling to it now would stop one line short
            output.schedule.Execute(() => output.ScrollTo(line));
        }

        public void ClearOutput() => output.Clear();

        protected override void OnOpened()
        {
            IsOpen = true;
            historyIndex = history.Count;
            input.SetValueWithoutNotify(string.Empty);
        }

        protected override void OnClosed() => IsOpen = false;

        void OnKeyDown(KeyDownEvent keyEvent)
        {
            // the press that opens or closes the console also types its character; the toggle action already handled the key
            if (keyEvent.character == ToggleCharacter || keyEvent.keyCode == KeyCode.BackQuote)
            {
                keyEvent.StopImmediatePropagation();
                return;
            }

            if (keyEvent.keyCode == KeyCode.Return || keyEvent.keyCode == KeyCode.KeypadEnter)
            {
                Submit();
                keyEvent.StopImmediatePropagation();
                return;
            }

            // the character halves of Enter and Tab; the field would otherwise act on them as well as this code
            if (keyEvent.character == '\n' || keyEvent.character == '\r' || keyEvent.character == '\t') keyEvent.StopImmediatePropagation();
        }

        void OnNavigationMove(NavigationMoveEvent moveEvent)
        {
            // arrows and Tab would walk focus out of the field, leaving nothing to type into
            input.focusController?.IgnoreEvent(moveEvent);
            moveEvent.StopPropagation();
            if (moveEvent.direction == NavigationMoveEvent.Direction.Up) StepHistory(-1);
            else if (moveEvent.direction == NavigationMoveEvent.Direction.Down) StepHistory(1);
            // Tab arrives as navigation to the next element, not as a key the field keeps
            else if (moveEvent.direction == NavigationMoveEvent.Direction.Next) Complete();
        }

        // command names only; arguments are free text each command parses its own way
        void Complete()
        {
            string typed = input.value;
            // past the first word there's no list of names to complete from
            if (typed.Contains(' ')) return;

            var matches = new List<string>(DebugCommands.NamesStartingWith(typed));
            if (matches.Count == 0) return;
            if (matches.Count == 1)
            {
                SetInput(matches[0] + " ");
                return;
            }

            // several matches: extend to what they all share, and list them so the next letter is obvious
            Print(string.Join("   ", matches));
            SetInput(SharedPrefix(matches));
        }

        static string SharedPrefix(List<string> names)
        {
            string prefix = names[0];
            foreach (string name in names)
            {
                int length = 0;
                while (length < prefix.Length && length < name.Length && char.ToLowerInvariant(prefix[length]) == char.ToLowerInvariant(name[length])) length++;
                prefix = prefix[..length];
            }
            return prefix;
        }

        void SetInput(string text)
        {
            input.SetValueWithoutNotify(text);
            // caret at the end, so typing carries on from the completed or recalled text
            input.schedule.Execute(() => input.SelectRange(text.Length, text.Length));
        }

        void Submit()
        {
            string line = input.value.Trim();
            input.SetValueWithoutNotify(string.Empty);
            if (line.Length == 0) return;

            // repeating the same command shouldn't fill history with copies of it
            if (history.Count == 0 || history[^1] != line) history.Add(line);
            if (history.Count > MaxHistory) history.RemoveAt(0);
            historyIndex = history.Count;

            Print("> " + line);
            Print(DebugCommands.Execute(line));
        }

        void StepHistory(int step)
        {
            if (history.Count == 0) return;
            historyIndex = Mathf.Clamp(historyIndex + step, 0, history.Count);
            SetInput(historyIndex < history.Count ? history[historyIndex] : string.Empty);
        }

        // styled inline: the theme ships in release builds, and this screen doesn't
        static VisualElement Build()
        {
            var root = new VisualElement { pickingMode = PickingMode.Ignore };

            var panel = new VisualElement { name = "console-panel" };
            panel.style.position = Position.Absolute;
            panel.style.left = 0;
            panel.style.right = 0;
            panel.style.top = 0;
            panel.style.height = Length.Percent(40);
            panel.style.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 0.92f);
            panel.style.paddingLeft = 12;
            panel.style.paddingRight = 12;
            panel.style.paddingTop = 8;
            panel.style.paddingBottom = 8;
            panel.style.borderBottomWidth = 1;
            panel.style.borderBottomColor = new Color(1f, 1f, 1f, 0.15f);

            var output = new ScrollView(ScrollViewMode.Vertical) { name = "console-output" };
            output.style.flexGrow = 1;
            output.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            panel.Add(output);

            var input = new TextField { name = "console-input" };
            input.AddToClassList(DefaultFocusClass);
            input.style.marginTop = 6;
            panel.Add(input);

            root.Add(panel);
            return root;
        }
    }
}
