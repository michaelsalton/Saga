using System;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // rolls the credits up the screen once, then closes itself
    public class CreditsScreen : UIScreen
    {
        public const string SectionUssClassName = "credits__section";
        public const string HeadingUssClassName = "credits__heading";
        public const string NameUssClassName = "credits__name";

        readonly VisualElement viewport;
        readonly VisualElement roll;
        readonly float pixelsPerSecond;
        IVisualElementScheduledItem ticker;
        // the roll's top edge relative to the viewport's top; NaN until the first tick that has a layout to measure
        float offset;

        public override bool HidesScene => true;

        public CreditsScreen(VisualTreeAsset template, Credits credits, float pixelsPerSecond) : base(template)
        {
            this.pixelsPerSecond = pixelsPerSecond;
            viewport = Root.Q("viewport");
            roll = Root.Q("roll");
            Root.Q<Button>("back").clicked += Close;
            Build(credits);
        }

        protected override void OnOpened()
        {
            offset = float.NaN;
            // hidden until the first tick places it, or it flashes at the top for a frame before dropping below the edge
            roll.style.visibility = Visibility.Hidden;
            // every panel update; it stops by itself if the screen leaves the panel, and OnClosed pauses it anyway
            ticker = Root.schedule.Execute(Step).Every(0);
        }

        protected override void OnClosed()
        {
            ticker?.Pause();
            ticker = null;
        }

        void Step(TimerState timer)
        {
            float viewportHeight = viewport.layout.height;
            float rollHeight = roll.layout.height;
            // the first tick after opening can run before layout has sized anything
            if (float.IsNaN(rollHeight) || float.IsNaN(viewportHeight) || viewportHeight <= 0f) return;

            // starts just below the bottom edge
            if (float.IsNaN(offset)) offset = viewportHeight;
            // the scheduler's delta is real milliseconds, so the roll keeps moving under the pause menu's time scale of 0
            offset -= pixelsPerSecond * timer.deltaTime / 1000f;

            // the last line has left the top edge
            if (offset < -rollHeight)
            {
                ticker?.Pause();
                if (Stack?.Top == this) Close();
                return;
            }

            // a translate moves the already laid-out roll; changing top instead would re-run layout on every label each frame
            roll.style.translate = new Translate(0, offset);
            roll.style.visibility = Visibility.Visible;
        }

        void Build(Credits credits)
        {
            if (credits == null) return;
            foreach (var section in credits.Sections)
            {
                var block = new VisualElement();
                block.AddToClassList(SectionUssClassName);
                if (!string.IsNullOrEmpty(section.heading)) block.Add(CreateLabel(section.heading, HeadingUssClassName));
                foreach (var name in section.names ?? Array.Empty<string>())
                {
                    if (!string.IsNullOrEmpty(name)) block.Add(CreateLabel(name, NameUssClassName));
                }
                roll.Add(block);
            }
        }

        static Label CreateLabel(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
