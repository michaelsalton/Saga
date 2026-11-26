using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class NoteScreen : UIScreen
    {
        readonly Label titleLabel;
        readonly Label bodyLabel;
        readonly Image picture;
        readonly ScrollView page;
        readonly InputAction scrollAction;

        public NoteScreen(VisualTreeAsset template, InputAction scrollAction) : base(template)
        {
            this.scrollAction = scrollAction;
            titleLabel = Root.Q<Label>("title");
            bodyLabel = Root.Q<Label>("body");
            picture = Root.Q<Image>("image");
            // letterboxes inside the element's box instead of stretching a photo out of proportion
            picture.scaleMode = ScaleMode.ScaleToFit;
            page = Root.Q<ScrollView>("page");
            Root.Q<Button>("back").clicked += Close;
            // focus sits on Close, so the page itself never sees the gamepad without this
            new StickScroller(page, scrollAction, () => Stack?.Top == this);
        }

        public void SetNote(NoteAsset note)
        {
            string title = note.Title;
            string body = note.Body;
            Texture2D image = note.Image;
            titleLabel.text = title;
            // an untitled scrap shouldn't keep an empty heading's margin above the text
            titleLabel.style.display = string.IsNullOrEmpty(title) ? DisplayStyle.None : DisplayStyle.Flex;
            picture.image = image;
            picture.style.display = image != null ? DisplayStyle.Flex : DisplayStyle.None;
            bodyLabel.text = body;
            // an image-only note shouldn't leave an empty paragraph's margin under the picture
            bodyLabel.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        protected override void OnOpened()
        {
            // one instance serves every note, so each open has to start back at the top
            page.scrollOffset = Vector2.zero;
            scrollAction.Enable();
        }

        protected override void OnClosed() => scrollAction.Disable();
    }
}
