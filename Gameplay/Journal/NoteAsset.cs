using UnityEngine;

namespace Saga.Gameplay
{
    // an asset instead of fields on Readable, so the journal can keep it after the scene that held it unloads
    [CreateAssetMenu(menuName = "Saga/Note")]
    public class NoteAsset : ScriptableObject
    {
        public enum Kind { Note, Image }

        // decides the menu tab; a note can carry a picture and still be a note
        [SerializeField] Kind kind;
        [SerializeField] string title;
        // rich text tags like <b> and <i> render in the note
        [TextArea(6, 20)]
        [SerializeField] string body;
        // import as Texture Type Default, or turn mipmaps on: a large photo drawn small aliases without them
        [SerializeField] Texture2D image;

        public Kind EntryKind => kind;
        public string Title => title;
        public string Body => body;
        public Texture2D Image => image;
    }
}
