using System;
using System.Collections.Generic;
using UnityEngine;

namespace Saga.Gameplay
{
    // an asset instead of fields on Readable, so the journal can keep it after the scene that held it unloads
    [CreateAssetMenu(menuName = "Saga/Note")]
    public class NoteAsset : ScriptableObject, IMenuEntry
    {
        public enum Kind { Note, Image }

        // decides the menu tab; a note can carry a picture and still be a note
        [SerializeField] Kind kind;
        // 1-based to match the generic "Type 1" names; past the end lists it under the last category
        [Tooltip("Which of the game menu's Journal Categories this is listed under; 1 is the first.")]
        // drawn as a dropdown of the game menu's category names; MenuCategoryDrawer also keeps it at 1 or more
        [MenuCategory(MenuCategoryAttribute.Journal)]
        [SerializeField] int category = 1;
        [SerializeField] string title;
        // rich text tags like <b> and <i> render in the note
        [TextArea(6, 20)]
        [SerializeField] string body;
        // import as Texture Type Default, or turn mipmaps on: a large photo drawn small aliases without them
        [SerializeField] Texture2D image;
        // white on transparent, tinted by the menu; empty uses the journal's note or image icon
        [Tooltip("Optional icon for this entry in the Journal list, drawn white on transparent. Empty uses the default note or image icon.")]
        [SerializeField] Texture2D icon;
        [Tooltip("Glossary entries unlocked when the player picks this note up, e.g. the people and places it mentions.")]
        [SerializeField] GlossaryEntry[] glossaryEntries = Array.Empty<GlossaryEntry>();

        public Kind EntryKind => kind;
        public Texture2D Icon => icon;
        public int Category => category;
        public string Title => title;
        public string Body => body;
        public Texture2D Image => image;
        public IReadOnlyList<GlossaryEntry> GlossaryEntries => glossaryEntries ?? Array.Empty<GlossaryEntry>();
        // a photo is the entry itself, so it gets the taller frame; a note's picture is an illustration beside its text
        public bool LargeImage => kind == Kind.Image;
    }
}
