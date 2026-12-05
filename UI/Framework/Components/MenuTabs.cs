using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [UxmlElement]
    public partial class MenuTabs : VisualElement
    {
        public const string UssClassName = "menu-tabs";
        public const string HeaderRowUssClassName = UssClassName + "__header-row";
        // the headers and their indicator, between the optional shoulder-button hints at the row's ends
        public const string HeadersUssClassName = UssClassName + "__headers";
        public const string HintUssClassName = UssClassName + "__hint";
        public const string HeaderUssClassName = UssClassName + "__header";
        public const string SelectedHeaderUssClassName = HeaderUssClassName + "--selected";
        public const string ContentUssClassName = UssClassName + "__content";
        // one underline for the whole row that slides to the selected header, instead of each header drawing its own
        public const string IndicatorUssClassName = UssClassName + "__indicator";
        public const string IndicatorSnapUssClassName = IndicatorUssClassName + "--snap";

        readonly VisualElement headerRow;
        readonly VisualElement headers;
        readonly VisualElement content;
        readonly VisualElement indicator;
        int selectedIndex;
        // false until the underline has been put under a header once; that first placement jumps instead of sliding in from the row's corner
        bool indicatorPlaced;

        public event Action<int> SelectedIndexChanged;

        // input action paths (e.g. UI/PreviousTab) shown as button hints at the left and right ends of the header row; empty shows none
        [UxmlAttribute]
        public string PreviousHint { get; set; }

        [UxmlAttribute]
        public string NextHint { get; set; }

        // shows every header in capitals, whatever case its localized label arrives in
        [UxmlAttribute]
        public bool UppercaseLabels { get; set; }

        // UXML children land in the content area, under the generated header row
        public override VisualElement contentContainer => content;

        public int TabCount => content.childCount;
        public MenuTab SelectedTab => selectedIndex < content.childCount ? content[selectedIndex] as MenuTab : null;

        public int SelectedIndex
        {
            get => selectedIndex;
            set
            {
                int clamped = Mathf.Clamp(value, 0, Mathf.Max(0, TabCount - 1));
                if (clamped == selectedIndex) return;
                selectedIndex = clamped;
                ApplySelection();
                UICueEvent.Send(this, UICue.TabSwitch);
                SelectedIndexChanged?.Invoke(selectedIndex);
            }
        }

        public MenuTabs()
        {
            AddToClassList(UssClassName);
            headerRow = new VisualElement();
            headerRow.AddToClassList(HeaderRowUssClassName);
            hierarchy.Add(headerRow);
            headers = new VisualElement();
            headers.AddToClassList(HeadersUssClassName);
            content = new VisualElement();
            content.AddToClassList(ContentUssClassName);
            hierarchy.Add(content);
            indicator = new VisualElement { pickingMode = PickingMode.Ignore };
            indicator.AddToClassList(IndicatorUssClassName);
            // UXML adds the tabs after the constructor runs, so the headers can only be built once the tree is complete
            RegisterCallback<AttachToPanelEvent>(_ => RebuildHeaders());
        }

        internal string FormatLabel(string label) => UppercaseLabels && label != null ? label.ToUpper(CultureInfo.CurrentCulture) : label;

        void RebuildHeaders()
        {
            headerRow.Clear();
            headers.Clear();
            AddHint(PreviousHint);
            headerRow.Add(headers);
            AddHint(NextHint);
            for (int i = 0; i < content.childCount; i++)
            {
                int index = i;
                // mouse-only: LB/RB switches tabs, so the gamepad never has to navigate up into the header row
                var tab = content[i] as MenuTab;
                var header = new Button(() => SelectedIndex = index) { text = FormatLabel(tab?.Label), focusable = false };
                header.AddToClassList(HeaderUssClassName);
                if (tab != null) tab.Header = header;
                // a header's width only settles once its localized text arrives, so the underline is fitted again whenever it changes
                header.RegisterCallback<GeometryChangedEvent>(_ => PlaceIndicator());
                headers.Add(header);
            }
            // absolutely positioned, so it rides along the bottom of the row without taking a slot in it
            headers.Add(indicator);
            indicatorPlaced = false;
            ApplySelection();
        }

        void AddHint(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            var hint = new ControlHint { Action = action };
            hint.AddToClassList(HintUssClassName);
            headerRow.Add(hint);
        }

        void ApplySelection()
        {
            for (int i = 0; i < content.childCount; i++)
            {
                content[i].style.display = i == selectedIndex ? DisplayStyle.Flex : DisplayStyle.None;
            }
            for (int i = 0; i < headers.childCount; i++)
            {
                headers[i].EnableInClassList(SelectedHeaderUssClassName, i == selectedIndex);
            }
            PlaceIndicator();
        }

        void PlaceIndicator()
        {
            // the indicator is the last child of headers, so selectedIndex always names a header, never the indicator itself
            if (selectedIndex >= headers.childCount - 1) return;
            var header = headers[selectedIndex];
            // no layout yet: the geometry callback calls back once there is one
            if (float.IsNaN(header.layout.width) || header.layout.width <= 0f) return;
            if (!indicatorPlaced) Motion.Snap(indicator, IndicatorSnapUssClassName);
            indicatorPlaced = true;
            // only x and width follow the header; USS pins the line to the row's bottom edge and sets its thickness
            var target = new Rect(header.layout.x, indicator.layout.y, header.layout.width, indicator.resolvedStyle.height);
            Motion.Cover(indicator, target);
        }
    }
}
