using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.DevTools
{
    // one bar per frame: an average over many frames hides the single long one a player sees as a stutter
    public class FrameGraph : VisualElement
    {
        const int SampleCount = 240;
        // the top of the graph; a frame longer than this is clipped, and the colour already says it's bad
        const float CeilingMilliseconds = 50f;
        // 60 and 30 fps; in milliseconds because costs add in milliseconds, and in fps they don't
        const float SixtyFpsMilliseconds = 1000f / 60f;
        const float ThirtyFpsMilliseconds = 1000f / 30f;

        static readonly Color GoodColor = new(0.35f, 0.8f, 0.45f);
        static readonly Color SlowColor = new(0.95f, 0.75f, 0.25f);
        static readonly Color HitchColor = new(0.95f, 0.3f, 0.3f);
        static readonly Color GuideColor = new(1f, 1f, 1f, 0.35f);

        // a ring buffer: writeIndex is the oldest sample, about to be overwritten
        readonly float[] samples = new float[SampleCount];
        int writeIndex;

        public FrameGraph()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void Push(float milliseconds)
        {
            samples[writeIndex] = milliseconds;
            writeIndex = (writeIndex + 1) % SampleCount;
            // the mesh is only rebuilt when asked; without this the graph would freeze on its first frame
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Rect area = contentRect;
            if (area.width <= 0f || area.height <= 0f) return;
            Painter2D painter = context.painter2D;
            float barWidth = area.width / SampleCount;

            for (int i = 0; i < SampleCount; i++)
            {
                // oldest at the left edge, so the graph scrolls instead of a cursor sweeping across it
                float milliseconds = samples[(writeIndex + i) % SampleCount];
                if (milliseconds <= 0f) continue;
                float height = Mathf.Min(milliseconds / CeilingMilliseconds, 1f) * area.height;
                float left = i * barWidth;
                painter.fillColor = milliseconds > ThirtyFpsMilliseconds ? HitchColor : milliseconds > SixtyFpsMilliseconds ? SlowColor : GoodColor;
                painter.BeginPath();
                painter.MoveTo(new Vector2(left, area.height));
                painter.LineTo(new Vector2(left, area.height - height));
                painter.LineTo(new Vector2(left + barWidth, area.height - height));
                painter.LineTo(new Vector2(left + barWidth, area.height));
                painter.ClosePath();
                painter.Fill();
            }

            DrawGuide(painter, area, SixtyFpsMilliseconds);
            DrawGuide(painter, area, ThirtyFpsMilliseconds);
        }

        static void DrawGuide(Painter2D painter, Rect area, float milliseconds)
        {
            // y grows downward in UI space, so a taller frame is a smaller y
            float y = area.height - milliseconds / CeilingMilliseconds * area.height;
            painter.strokeColor = GuideColor;
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(0f, y));
            painter.LineTo(new Vector2(area.width, y));
            painter.Stroke();
        }
    }
}
