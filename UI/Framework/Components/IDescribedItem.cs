using System;
using System.Collections.Generic;

namespace Saga.UI
{
    // a menu item the info panel beside its MenuPanel can explain: what it does, and for a list of options, what each one does
    public interface IDescribedItem
    {
        string InfoTitle { get; }
        string Description { get; }
        // null when the item has no options to explain one by one; descriptions line up with names by index
        IReadOnlyList<string> OptionNames { get; }
        IReadOnlyList<string> OptionDescriptions { get; }
        // index into OptionNames, or -1
        int SelectedOption { get; }
        // the text changed (a language switch) or another option was picked while the panel shows this item
        event Action DescriptionChanged;
    }
}
