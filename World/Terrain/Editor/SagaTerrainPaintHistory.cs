using System.Collections.Generic;
using Saga.World;
using UnityEditor;
using UnityEngine;

namespace Saga.World.Editor
{
    // undo for paint strokes: Unity's undo only snapshots serialized objects, and the paint is an 8 MB byte array, so each stroke's rectangle is kept here and Unity's undo just moves a position through the list
    class SagaTerrainPaintHistory : ScriptableObject
    {
        class Stroke
        {
            public SagaTerrainData data;
            public int resolution;
            public RectInt area;
            public byte[] before;
            public byte[] after;
        }

        // lost on a domain reload; undoing past a reload then finds no stroke and leaves the paint as it is
        static readonly List<Stroke> Strokes = new List<Stroke>();
        // how many strokes are currently applied to the paint
        static int applied;
        static SagaTerrainPaintHistory instance;

        // the one serialized value Unity's undo restores; the undo callback walks the paint to match it
        [SerializeField] int position;

        [InitializeOnLoadMethod]
        static void Register()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        static SagaTerrainPaintHistory Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = CreateInstance<SagaTerrainPaintHistory>();
                    instance.hideFlags = HideFlags.HideAndDontSave;
                    instance.position = applied;
                }
                return instance;
            }
        }

        public static void Record(SagaTerrainData data, RectInt area, byte[] samplesBefore)
        {
            // fetched before the count moves, so a freshly made instance starts at the old position and the undo snapshot below captures that
            SagaTerrainPaintHistory history = Instance;
            // a new stroke after some undos drops the strokes that could have been redone, as Unity does
            Strokes.RemoveRange(applied, Strokes.Count - applied);
            Strokes.Add(new Stroke
            {
                data = data,
                resolution = data.Resolution,
                area = area,
                before = CopyArea(samplesBefore, data.Resolution, area),
                after = CopyArea(data.PaintSamples, data.Resolution, area),
            });
            applied = Strokes.Count;

            Undo.RecordObject(history, "Paint Terrain");
            history.position = applied;
        }

        static void OnUndoRedo()
        {
            if (instance == null)
                return;
            int target = Mathf.Clamp(instance.position, 0, Strokes.Count);
            var changed = new HashSet<SagaTerrainData>();
            while (applied > target)
            {
                applied--;
                Restore(Strokes[applied], Strokes[applied].before, changed);
            }
            while (applied < target)
            {
                Restore(Strokes[applied], Strokes[applied].after, changed);
                applied++;
            }

            foreach (SagaTerrainData data in changed)
            {
                data.NotifyPaintChanged();
                SagaTerrainPaintTool.Save(data);
            }
        }

        static void Restore(Stroke stroke, byte[] areaSamples, HashSet<SagaTerrainData> changed)
        {
            // a deleted asset or a resolution change since the stroke leaves nothing this rectangle still lines up with
            if (stroke.data == null || stroke.data.Resolution != stroke.resolution)
                return;
            PasteArea(areaSamples, stroke.data.PaintSamples, stroke.resolution, stroke.area);
            changed.Add(stroke.data);
        }

        static byte[] CopyArea(byte[] samples, int resolution, RectInt area)
        {
            int slots = SagaTerrainData.PaintSlotCount;
            int rowBytes = area.width * slots;
            var copy = new byte[rowBytes * area.height];
            for (int row = 0; row < area.height; row++)
                System.Buffer.BlockCopy(samples, ((area.y + row) * resolution + area.x) * slots, copy, row * rowBytes, rowBytes);
            return copy;
        }

        static void PasteArea(byte[] areaSamples, byte[] samples, int resolution, RectInt area)
        {
            int slots = SagaTerrainData.PaintSlotCount;
            int rowBytes = area.width * slots;
            for (int row = 0; row < area.height; row++)
                System.Buffer.BlockCopy(areaSamples, row * rowBytes, samples, ((area.y + row) * resolution + area.x) * slots, rowBytes);
        }
    }
}
