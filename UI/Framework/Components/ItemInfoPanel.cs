using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // beside a MenuPanel: explains the focused item and, for a stepper, every option with the selected one picked out
    public class ItemInfoPanel : VisualElement
    {
        public const string UssClassName = "item-info";
        public const string TitleUssClassName = UssClassName + "__title";
        public const string DescriptionUssClassName = UssClassName + "__description";
        public const string OptionsUssClassName = UssClassName + "__options";
        public const string OptionUssClassName = UssClassName + "__option";
        public const string OptionNameUssClassName = UssClassName + "__option-name";
        public const string OptionTextUssClassName = UssClassName + "__option-text";
        public const string OptionSelectedUssClassName = OptionUssClassName + "--selected";

        readonly Label title;
        readonly Label description;
        readonly VisualElement options;
        IDescribedItem item;

        public ItemInfoPanel()
        {
            AddToClassList(UssClassName);
            // only ever read: the mouse passes through to the menu, so clicking the panel doesn't clear the menu's focus
            pickingMode = PickingMode.Ignore;
            title = CreateLabel(TitleUssClassName);
            description = CreateLabel(DescriptionUssClassName);
            options = new VisualElement { pickingMode = PickingMode.Ignore };
            options.AddToClassList(OptionsUssClassName);
            Add(title);
            Add(description);
            Add(options);
            style.display = DisplayStyle.None;
        }

        // an item with nothing to say gets no panel, rather than a panel with only a title
        public static bool HasContent(IDescribedItem item) =>
            item != null && (!string.IsNullOrEmpty(item.Description) || HasOptionDescriptions(item));

        // null hides the panel, e.g. when focus moves to Confirm or Back
        public void Show(IDescribedItem newItem)
        {
            if (item == newItem) return;
            if (item != null) item.DescriptionChanged -= Refresh;
            item = newItem;
            if (item != null) item.DescriptionChanged += Refresh;
            Refresh();
        }

        void Refresh()
        {
            if (!HasContent(item))
            {
                style.display = DisplayStyle.None;
                return;
            }
            style.display = DisplayStyle.Flex;
            title.text = item.InfoTitle;
            description.text = item.Description;
            description.style.display = string.IsNullOrEmpty(item.Description) ? DisplayStyle.None : DisplayStyle.Flex;
            RefreshOptions();
        }

        void RefreshOptions()
        {
            var names = item.OptionNames;
            var texts = item.OptionDescriptions;
            int count = HasOptionDescriptions(item) ? names.Count : 0;
            // rows are kept and reused, so stepping through options doesn't rebuild the panel every press
            while (options.childCount < count) options.Add(CreateOptionRow());
            for (int i = 0; i < options.childCount; i++)
            {
                var row = options[i];
                row.style.display = i < count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= count) continue;
                row.Q<Label>(className: OptionNameUssClassName).text = names[i];
                // a list shorter than the choices leaves the extra options named but unexplained
                var text = row.Q<Label>(className: OptionTextUssClassName);
                text.text = i < texts.Count ? texts[i] : string.Empty;
                text.style.display = string.IsNullOrEmpty(text.text) ? DisplayStyle.None : DisplayStyle.Flex;
                row.EnableInClassList(OptionSelectedUssClassName, i == item.SelectedOption);
            }
            options.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static bool HasOptionDescriptions(IDescribedItem item) =>
            item.OptionNames is { Count: > 0 } && item.OptionDescriptions is IReadOnlyList<string> texts && HasAnyText(texts);

        static bool HasAnyText(IReadOnlyList<string> texts)
        {
            for (int i = 0; i < texts.Count; i++)
                if (!string.IsNullOrEmpty(texts[i])) return true;
            return false;
        }

        static VisualElement CreateOptionRow()
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList(OptionUssClassName);
            row.Add(CreateLabel(OptionNameUssClassName));
            row.Add(CreateLabel(OptionTextUssClassName));
            return row;
        }

        static Label CreateLabel(string className)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
