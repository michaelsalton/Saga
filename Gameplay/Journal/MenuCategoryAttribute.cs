using UnityEngine;

namespace Saga.Gameplay
{
    // draws a 1-based category number as a dropdown of the game menu's names for that tab; Gameplay can't see the UI, so it names the list by field
    public class MenuCategoryAttribute : PropertyAttribute
    {
        public const string Journal = "journalCategories";
        public const string Glossary = "glossaryCategories";

        // the GameMenuController field holding the names
        public readonly string ListField;

        public MenuCategoryAttribute(string listField) => ListField = listField;
    }
}
