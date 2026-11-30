using UnityEngine;

namespace Saga.Gameplay
{
    // what the game menu's list tabs show: notes and images in the Journal, terms in the Glossary
    public interface IMenuEntry
    {
        string Title { get; }
        string Body { get; }
        Texture2D Image { get; }
        // white on transparent, tinted by the menu; null uses the tab's default icon for this kind of entry
        Texture2D Icon { get; }
        // 1-based into the tab's category list on GameMenuController
        int Category { get; }
        // a picture that is the entry (a photo), rather than an illustration beside text, gets a taller frame
        bool LargeImage { get; }
    }
}
