using UnityEngine;

namespace Saga.Gameplay
{
    // a term the player learns: a person, place or thing the game wants them to be able to look up
    [CreateAssetMenu(menuName = "Saga/Glossary Entry")]
    public class GlossaryEntry : ScriptableObject, IMenuEntry
    {
        [SerializeField] string term;
        // rich text tags like <b> and <i> render in the reader
        [TextArea(6, 20)]
        [SerializeField] string description;
        [Tooltip("Optional picture shown above the description.")]
        [SerializeField] Texture2D image;
        [Tooltip("Optional icon for this entry in the Glossary list, drawn white on transparent. Empty uses the default glossary icon.")]
        [SerializeField] Texture2D icon;
        // 1-based to match the generic "Type 1" names; past the end lists it under the last category
        [Tooltip("Which of the game menu's Glossary Categories this is listed under; 1 is the first.")]
        // drawn as a dropdown of the game menu's category names; MenuCategoryDrawer also keeps it at 1 or more
        [MenuCategory(MenuCategoryAttribute.Glossary)]
        [SerializeField] int category = 1;
        [Tooltip("Unlocked as soon as a game starts, with no trigger or pickup, e.g. a welcome entry. Needs to be in the scene's Glossary Catalog.")]
        [SerializeField] bool unlockedFromStart;

        public string Term => term;
        public bool UnlockedFromStart => unlockedFromStart;
        public string Description => description;

        public string Title => term;
        public string Body => description;
        public Texture2D Image => image;
        public Texture2D Icon => icon;
        public int Category => category;
        public bool LargeImage => false;
    }
}
