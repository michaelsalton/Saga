using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // a clump of crossed cards, each showing one rectangle of an atlas; SagaGrass builds its draw meshes from this, so no GameObject holds one
    [CreateAssetMenu(menuName = "Saga/World/Grass Clump", fileName = "GrassClump")]
    public class GrassClumpProfile : ScriptableObject
    {
        [Tooltip("The atlas the rectangles are cut from. Only the editor reads it, to detect them.")]
        [SerializeField] Texture2D atlas;

        [Tooltip("Pixel size of the atlas the rectangles are measured in.")]
        [SerializeField] Vector2Int atlasSize = new Vector2Int(2048, 2048);

        [Tooltip("Rectangles in pixels from the atlas's top-left, as an image editor reports them. Each card picks one; its bottom edge is the roots. Leave empty to detect them from the atlas's alpha, or use the context menu's Detect Atlas Rects.")]
        [SerializeField] List<RectInt> atlasRectsPixels = new List<RectInt>();

        [Range(1, 16)] [SerializeField] int cardCount = 3;

        [Tooltip("Vertical subdivisions per card. One row bends like a hinged board; more let the wind curve it.")]
        [Range(1, 8)] [SerializeField] int rows = 4;

        [Tooltip("Metres from root to tip of the tallest rectangle. Shorter rectangles make proportionally shorter cards.")]
        [Min(0.01f)] [SerializeField] float height = 0.4f;

        [Tooltip("Metres from the clump centre a card's root can land. 0 crosses every card at the centre in an even fan, for tuft cards; above 0 the cards scatter with random facings, for wide strip cards and single stems.")]
        [Min(0f)] [SerializeField] float rootSpread = 0f;

        [Tooltip("Picks each card's rectangle and root position. Change it for a different arrangement of the same atlas.")]
        [SerializeField] int seed = 1;

        [Tooltip("Degrees each card leans off vertical, alternating sides so the clump splays open.")]
        [Range(0f, 30f)] [SerializeField] float splay = 10f;

        [Tooltip("0 keeps each card's flat normal; 1 points normals out from a dome under the clump so it shades as one mass.")]
        [Range(0f, 1f)] [SerializeField] float normalRounding = 1f;

        // bumped on every edit and never saved, so a scatter holding a mesh built from this can tell it's stale
        public int Version { get; private set; }

        void OnValidate()
        {
            Version++;
#if UNITY_EDITOR
            // deferred: detection blits and reads back the atlas, which shouldn't run inside an inspector event
            if (atlas != null && (atlasRectsPixels == null || atlasRectsPixels.Count == 0))
                UnityEditor.EditorApplication.delayCall += DetectAtlasRects;
#endif
        }

        public void Build(Mesh mesh)
        {
            mesh.Clear();
            // an empty mesh, which SagaGrass skips drawing
            if (atlasRectsPixels == null || atlasRectsPixels.Count == 0)
                return;

            int tallestPixels = 1;
            int widestPixels = 1;
            foreach (RectInt rect in atlasRectsPixels)
            {
                tallestPixels = Mathf.Max(tallestPixels, rect.height);
                widestPixels = Mathf.Max(widestPixels, rect.width);
            }
            // one scale for the whole atlas, so a short stalk stays short beside a tall one instead of every card stretching to the same height
            float metresPerPixel = height / tallestPixels;

            // seeded so the same settings always rebuild the same clump
            var random = new System.Random(seed);
            // farthest a card's end can reach from the clump centre
            float footprintRadius = rootSpread + widestPixels * metresPerPixel * 0.5f;
            // at least as deep as the footprint is wide, so even a wide card's far end tilts under 45 degrees and shades like a mound instead of a wall
            Vector3 domeCentre = new Vector3(0f, -Mathf.Max(height, footprintRadius), 0f);

            int verticesPerCard = (rows + 1) * 2;
            var positions = new Vector3[cardCount * verticesPerCard];
            var normals = new Vector3[positions.Length];
            var uvs = new Vector2[positions.Length];
            var triangles = new int[cardCount * rows * 6];

            // a dealt deck instead of independent draws: every rect gets cardCount / rectCount cards, so four cards over four rects is one each; independent draws gave the whole field one lopsided mix, since every clump is this one mesh
            int[] dealtRects = new int[cardCount];
            for (int i = 0; i < cardCount; i++)
                dealtRects[i] = i % atlasRectsPixels.Count;
            // Fisher-Yates from the same seeded random, so the seed still decides which card gets which rect
            for (int i = cardCount - 1; i > 0; i--)
            {
                int swapIndex = random.Next(i + 1);
                (dealtRects[i], dealtRects[swapIndex]) = (dealtRects[swapIndex], dealtRects[i]);
            }

            for (int i = 0; i < cardCount; i++)
            {
                RectInt rect = atlasRectsPixels[dealtRects[i]];
                float uMin = (float)rect.xMin / atlasSize.x;
                float uMax = (float)rect.xMax / atlasSize.x;
                // image y runs top-down and Unity's v runs bottom-up, so the rectangle's bottom edge is the smaller v
                float vMin = 1f - (float)rect.yMax / atlasSize.y;
                float vMax = 1f - (float)rect.yMin / atlasSize.y;
                float cardWidth = rect.width * metresPerPixel;
                float cardHeight = rect.height * metresPerPixel;

                // square root so roots fill the disc evenly instead of bunching at the centre
                float rootDistance = rootSpread * Mathf.Sqrt((float)random.NextDouble());
                float rootAngle = (float)random.NextDouble() * Mathf.PI * 2f;
                Vector3 root = new Vector3(Mathf.Cos(rootAngle), 0f, Mathf.Sin(rootAngle)) * rootDistance;

                // 180 degrees: a two-sided card already covers the opposite direction; a scattered patch has no centre to fan around, so even spacing there would line cards up into visible rows
                float yaw = rootSpread > 0f ? (float)random.NextDouble() * 180f : i * 180f / cardCount;
                float lean = i % 2 == 0 ? splay : -splay;
                Quaternion cardRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(lean, 0f, 0f);
                Vector3 cardNormal = cardRotation * Vector3.back;

                for (int j = 0; j <= rows; j++)
                {
                    float v = (float)j / rows;
                    for (int side = 0; side < 2; side++)
                    {
                        float u = side;
                        int index = i * verticesPerCard + j * 2 + side;
                        positions[index] = root + cardRotation * new Vector3((u - 0.5f) * cardWidth, v * cardHeight, 0f);
                        Vector3 domeNormal = (positions[index] - domeCentre).normalized;
                        normals[index] = Vector3.Slerp(cardNormal, domeNormal, normalRounding).normalized;
                        uvs[index] = new Vector2(Mathf.Lerp(uMin, uMax, u), Mathf.Lerp(vMin, vMax, v));
                    }
                }

                for (int j = 0; j < rows; j++)
                {
                    int bottomLeft = i * verticesPerCard + j * 2;
                    int triangle = (i * rows + j) * 6;
                    triangles[triangle + 0] = bottomLeft;
                    triangles[triangle + 1] = bottomLeft + 2;
                    triangles[triangle + 2] = bottomLeft + 1;
                    triangles[triangle + 3] = bottomLeft + 1;
                    triangles[triangle + 4] = bottomLeft + 2;
                    triangles[triangle + 5] = bottomLeft + 3;
                }
            }

            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            // after normals, so the tangent frame is built around the rounded normals the normal map perturbs
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

#if UNITY_EDITOR
        [ContextMenu("Detect Atlas Rects")]
        void DetectAtlasRects()
        {
            // delayCall can fire after the asset was deleted
            if (this == null || atlas == null)
                return;

            int atlasWidth = atlas.width;
            int atlasHeight = atlas.height;
            // a render target is always CPU-readable, so the texture itself needs no Read/Write import flag
            RenderTexture target = RenderTexture.GetTemporary(atlasWidth, atlasHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(atlas, target);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var readback = new Texture2D(atlasWidth, atlasHeight, TextureFormat.RGBA32, false, true);
            readback.ReadPixels(new Rect(0, 0, atlasWidth, atlasHeight), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Color32[] pixels = readback.GetPixels32();
            DestroyImmediate(readback);

            // well under the clip cutoff, so faded blade tips the shader still draws stay inside the rect
            const byte detectionAlpha = 26;
            // wider than the space between blades of one tuft, narrower than the padding between atlas elements
            int minimumGap = Mathf.Max(4, atlasWidth / 64);

            bool Filled(int pixelColumn, int pixelRow) => pixels[pixelRow * atlasWidth + pixelColumn].a > detectionAlpha;

            var detected = new List<RectInt>();
            foreach (RangeInt rowBand in FindRuns(atlasHeight, minimumGap, pixelRow => AnyFilled(0, atlasWidth, pixelColumn => Filled(pixelColumn, pixelRow))))
            {
                foreach (RangeInt columnSpan in FindRuns(atlasWidth, minimumGap, pixelColumn => AnyFilled(rowBand.start, rowBand.end, pixelRow => Filled(pixelColumn, pixelRow))))
                {
                    // the band spans its tallest element; shrink to this one's rows so its bottom edge sits on its own roots
                    List<RangeInt> elementRows = FindRuns(rowBand.length, int.MaxValue, i => AnyFilled(columnSpan.start, columnSpan.end, pixelColumn => Filled(pixelColumn, rowBand.start + i)));
                    if (elementRows.Count == 0) continue;
                    int rowStart = rowBand.start + elementRows[0].start;
                    int rowEnd = rowBand.start + elementRows[0].end;
                    if (columnSpan.length < minimumGap || rowEnd - rowStart < minimumGap) continue;
                    // readback rows count up from the bottom; the list is measured from the top like an image editor
                    detected.Add(new RectInt(columnSpan.start, atlasHeight - rowEnd, columnSpan.length, rowEnd - rowStart));
                }
            }

            UnityEditor.Undo.RecordObject(this, "Detect Atlas Rects");
            atlasSize = new Vector2Int(atlasWidth, atlasHeight);
            atlasRectsPixels = detected;
            // a script write doesn't mark the asset dirty the way an inspector edit does, so without this the rects are lost on restart
            UnityEditor.EditorUtility.SetDirty(this);
            Version++;
        }

        static bool AnyFilled(int start, int end, System.Func<int, bool> filled)
        {
            for (int i = start; i < end; i++)
                if (filled(i)) return true;
            return false;
        }

        // gaps narrower than minimumGap are bridged, so the blades of one element stay one run
        static List<RangeInt> FindRuns(int count, int minimumGap, System.Func<int, bool> occupied)
        {
            var runs = new List<RangeInt>();
            int runStart = -1;
            int lastOccupied = -1;
            for (int i = 0; i < count; i++)
            {
                if (!occupied(i)) continue;
                if (runStart >= 0 && i - lastOccupied > minimumGap)
                {
                    runs.Add(new RangeInt(runStart, lastOccupied + 1 - runStart));
                    runStart = -1;
                }
                if (runStart < 0) runStart = i;
                lastOccupied = i;
            }
            if (runStart >= 0) runs.Add(new RangeInt(runStart, lastOccupied + 1 - runStart));
            return runs;
        }
#endif
    }
}
