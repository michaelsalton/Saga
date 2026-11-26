using Saga.Gameplay;

namespace Saga.DevTools
{
    // a caption with plain text instead of table entries, so the console can test the caption HUD before any caption content exists
    public class LiteralCaption : Caption
    {
        Kind kind;
        string speaker;
        string text;

        public override Kind CaptionKind => kind;

        public override string ResolveSpeaker() => speaker;

        public override string ResolveText() => text;

        public static LiteralCaption Create(Kind kind, string text, string speaker)
        {
            var caption = CreateInstance<LiteralCaption>();
            caption.kind = kind;
            caption.text = text;
            caption.speaker = speaker;
            return caption;
        }
    }
}
