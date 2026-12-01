using System;
using System.Collections.Generic;
using UnityEngine;

namespace Saga.World
{
    // paths stamped over the composed height and paint; recomputed from the enabled SagaPaths and never saved. A path edit restamps only the area it touches
    public partial class SagaTerrainData
    {
        // metres per wobble of a path's edge; long enough that the edge meanders instead of fraying
        const float EdgeNoiseWavelength = 7f;
        // metres per breakup patch; the paint grid needs two samples per wave, so near 1 m is the floor at 2049 over 1 km
        const float PatchWavelength = 2.5f;
        // offsets into the noise field, so the dirt's patches, the shoulder's patches and the edge meander don't line up
        static readonly Vector2 DirtPatchSeed = new Vector2(31.7f, -12.3f);
        static readonly Vector2 ShoulderPatchSeed = new Vector2(-57.1f, 44.9f);
        // rise over run along the path at which Slope Erosion has its full effect, about 17 degrees
        const float SteepGradient = 0.3f;
        // rise over run across the path at which Bank Asymmetry has its full effect, about 27 degrees
        const float SteepCrossSlope = 0.5f;
        // the cut bank shrinks by at most this share of its width, so it never collapses into a vertical step
        const float CutBankShrink = 0.6f;
        // the most Slope Erosion narrows a path, as a share of its width
        const float ErosionNarrowing = 0.25f;

        // one built centreline in this data's space, with everything the stamp interpolates along it
        class StampedCentreline
        {
            public SagaPath path;
            public Vector2[] points;
            public float[] gradedHeights;
            public float[] halfWidths;
            public float[] depthScales;
            public float[] shoulderScales;
            // which side is uphill and how steeply, -1 to 1; positive means the left side, looking along the path
            public float[] bankLeans;
        }

        // one centreline's claim on a sample: signed metres to it (positive on its left), where along it as segment plus fraction, and which centreline (-1 for none)
        struct Claim
        {
            public float signedDistance;
            public float along;
            public short centreline;
        }

        // a claim turned into what the profile functions need
        struct Candidate
        {
            public SagaPath path;
            public SagaPath.Section section;
            public float distance;
            public float gradedHeight;
        }

        [NonSerialized] readonly List<SagaPath> paths = new List<SagaPath>();
        [NonSerialized] readonly List<StampedCentreline> stampedCentrelines = new List<StampedCentreline>();
        // where each path last wrote, in grid samples, so editing or removing it knows what to restore
        [NonSerialized] readonly Dictionary<SagaPath, RectInt> stampedBounds = new Dictionary<SagaPath, RectInt>();
        [NonSerialized] readonly HashSet<SagaPath> dirtyPaths = new HashSet<SagaPath>();
        // areas whose paths were removed since the last flush; they have no current bounds to ask for
        [NonSerialized] RectInt removedArea;
        [NonSerialized] bool hasRemovedArea;
        [NonSerialized] bool pathRebuildQueued;

        // the composed height before any path, so a path edit can restore its area without recomposing the whole terrain; null while no path exists
        [NonSerialized] float[] naturalHeights;

        // the paths' coverage laid out like the paint samples; null when no path paints anything, so unpathed terrains pay nothing
        [NonSerialized] byte[] pathPaint;
        // the larger of hand paint and path paint per byte; what terrains upload and paint queries read
        [NonSerialized] byte[] composedPaint;
        [NonSerialized] bool composedPaintStale = true;

        // the paths stamping this data, so a path can tell whether its end meets another one; public because the editor's preview reads it from another assembly
        public IReadOnlyList<SagaPath> RegisteredPaths => paths;

        // raised after paths restamp part of the terrain, in grid samples, so terrains rebuild only the chunks inside it
        public event Action<RectInt> RegionChanged;

        public byte[] ComposedPaint
        {
            get
            {
                if (pathPaint == null)
                    return PaintSamples;
                if (composedPaintStale || composedPaint == null || composedPaint.Length != pathPaint.Length)
                {
                    byte[] handPaint = PaintSamples;
                    if (composedPaint == null || composedPaint.Length != pathPaint.Length)
                        composedPaint = new byte[pathPaint.Length];
                    // max, not sum: a path over hand-painted dirt is still just dirt
                    for (int i = 0; i < composedPaint.Length; i++)
                        composedPaint[i] = Math.Max(handPaint[i], pathPaint[i]);
                    composedPaintStale = false;
                }
                return composedPaint;
            }
        }

        public void AddPath(SagaPath path)
        {
            if (paths.Contains(path))
                return;
            paths.Add(path);
            QueuePathRebuild(path);
        }

        public void RemovePath(SagaPath path)
        {
            if (!paths.Remove(path))
                return;
            dirtyPaths.Remove(path);
            if (stampedBounds.TryGetValue(path, out RectInt bounds))
            {
                AddRemovedArea(bounds);
                stampedBounds.Remove(path);
            }
            QueuePathRebuild(null);
        }

        // a full recompose rebuilds every chunk, so a scene load enabling many paths or several edits in one frame collapse into one restamp
        public void QueuePathRebuild(SagaPath changedPath)
        {
            if (changedPath != null)
                dirtyPaths.Add(changedPath);
            if (pathRebuildQueued)
                return;
            pathRebuildQueued = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += FlushPathRebuild;
#endif
        }

        // player builds have no delayCall, so paths also call this from Update; whichever runs first does the work
        public void FlushPathRebuild()
        {
            if (this == null || !pathRebuildQueued)
                return;
            pathRebuildQueued = false;

            // the old area and the new one: the old needs its ground restored, the new needs the path stamped
            bool hasArea = hasRemovedArea;
            RectInt area = removedArea;
            foreach (SagaPath path in dirtyPaths)
            {
                if (path == null)
                    continue;
                if (stampedBounds.TryGetValue(path, out RectInt oldBounds))
                    area = Union(area, oldBounds, ref hasArea);
                if (TryGetPathBounds(path, out RectInt newBounds))
                    area = Union(area, newBounds, ref hasArea);
            }
            dirtyPaths.Clear();
            hasRemovedArea = false;

            // nothing composed yet: the first read composes with every path already registered
            if (heights == null)
                return;
            // no terrain is listening, e.g. while a scene unloads, so drop the heights and let the next reader compose
            if (Changed == null && RegionChanged == null)
            {
                heights = null;
                return;
            }
            // composed while no path existed, so the ground under a new path wasn't kept; the full compose keeps it from now on
            if (naturalHeights == null)
            {
                NotifyChanged();
                return;
            }
            if (!hasArea)
                return;

            ApplyPaths(area);
            RegionChanged?.Invoke(area);
        }

        void AddRemovedArea(RectInt bounds)
        {
            removedArea = Union(removedArea, bounds, ref hasRemovedArea);
        }

        static RectInt Union(RectInt area, RectInt bounds, ref bool hasArea)
        {
            if (!hasArea)
            {
                hasArea = true;
                return bounds;
            }
            int xMin = Mathf.Min(area.xMin, bounds.xMin);
            int yMin = Mathf.Min(area.yMin, bounds.yMin);
            int xMax = Mathf.Max(area.xMax, bounds.xMax);
            int yMax = Mathf.Max(area.yMax, bounds.yMax);
            return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
        }

        // called by Compose after smoothing, with the heights still untouched by paths
        void StoreNaturalHeights()
        {
            if (paths.Count == 0)
            {
                naturalHeights = null;
                return;
            }
            if (naturalHeights == null || naturalHeights.Length != heights.Length)
                naturalHeights = new float[heights.Length];
            Array.Copy(heights, naturalHeights, heights.Length);
        }

        // every sample any part of the path can reach, in grid samples, clamped to the terrain
        bool TryGetPathBounds(SagaPath path, out RectInt bounds)
        {
            bounds = default;
            if (path == null || !path.CanStamp)
                return false;
            bool hasArea = false;
            var points = new List<Vector2>();
            for (int centrelineIndex = 0; centrelineIndex < path.CentrelineCount; centrelineIndex++)
            {
                path.GetCentreline(centrelineIndex, Size, points);
                if (points.Count < 2)
                    continue;
                float widest = 0f;
                foreach (float halfWidth in path.GetHalfWidths(centrelineIndex))
                    widest = Mathf.Max(widest, halfWidth);
                bounds = Union(bounds, CentrelineBounds(points, widest + path.OuterReach + path.JunctionBlend), ref hasArea);
            }
            return hasArea;
        }

        RectInt CentrelineBounds(IReadOnlyList<Vector2> points, float reach)
        {
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (Vector2 point in points)
            {
                minX = Mathf.Min(minX, point.x);
                minZ = Mathf.Min(minZ, point.y);
                maxX = Mathf.Max(maxX, point.x);
                maxZ = Mathf.Max(maxZ, point.y);
            }
            float spacing = Spacing;
            int xMin = Mathf.Clamp(Mathf.FloorToInt((minX - reach) / spacing), 0, resolution);
            int zMin = Mathf.Clamp(Mathf.FloorToInt((minZ - reach) / spacing), 0, resolution);
            // RectInt's max is exclusive, so one past the last sample reached
            int xMax = Mathf.Clamp(Mathf.CeilToInt((maxX + reach) / spacing) + 1, 0, resolution);
            int zMax = Mathf.Clamp(Mathf.CeilToInt((maxZ + reach) / spacing) + 1, 0, resolution);
            return new RectInt(xMin, zMin, xMax - xMin, zMax - zMin);
        }

        // restores the natural ground inside the area, then stamps every path that reaches into it
        void ApplyPaths(RectInt area)
        {
            composedPaintStale = true;
            stampedCentrelines.Clear();
            paths.RemoveAll(path => path == null);

            int areaWidth = area.width;
            int areaHeight = area.height;
            if (naturalHeights != null)
            {
                for (int z = area.yMin; z < area.yMax; z++)
                    Array.Copy(naturalHeights, z * resolution + area.xMin, heights, z * resolution + area.xMin, areaWidth);
            }
            if (pathPaint != null)
            {
                for (int z = area.yMin; z < area.yMax; z++)
                    Array.Clear(pathPaint, (z * resolution + area.xMin) * PaintSlotCount, areaWidth * PaintSlotCount);
            }
            if (paths.Count == 0)
            {
                pathPaint = null;
                naturalHeights = null;
                stampedBounds.Clear();
                return;
            }
            if (areaWidth <= 0 || areaHeight <= 0)
                return;

            // the two nearest centrelines per sample, so where paths meet they can be blended instead of one cutting off the other
            var nearest = new Claim[areaWidth * areaHeight];
            var secondNearest = new Claim[areaWidth * areaHeight];
            for (int i = 0; i < nearest.Length; i++)
            {
                nearest[i].centreline = -1;
                secondNearest[i].centreline = -1;
            }

            // every path is measured on the natural ground, so a path crossing another grades against the hillside, not the other's cut
            var centrelinePoints = new List<Vector2>();
            foreach (SagaPath path in paths)
            {
                if (!path.CanStamp)
                    continue;
                bool hasBounds = false;
                RectInt pathBounds = default;
                for (int centrelineIndex = 0; centrelineIndex < path.CentrelineCount; centrelineIndex++)
                {
                    path.GetCentreline(centrelineIndex, Size, centrelinePoints);
                    if (centrelinePoints.Count < 2)
                        continue;
                    float[] builtHalfWidths = path.GetHalfWidths(centrelineIndex);
                    float widest = 0f;
                    foreach (float halfWidth in builtHalfWidths)
                        widest = Mathf.Max(widest, halfWidth);
                    RectInt centrelineBounds = CentrelineBounds(centrelinePoints, widest + path.OuterReach + path.JunctionBlend);
                    pathBounds = Union(pathBounds, centrelineBounds, ref hasBounds);
                    // measured whole even when only a corner is in the area, since grading reads along the full length
                    if (!centrelineBounds.Overlaps(area) || stampedCentrelines.Count >= short.MaxValue)
                        continue;
                    StampedCentreline stamped = MeasureCentreline(path, centrelinePoints, builtHalfWidths, path.GetTapers(centrelineIndex));
                    stampedCentrelines.Add(stamped);
                    RasterizeCentreline(stamped, (short)(stampedCentrelines.Count - 1), area, nearest, secondNearest);
                }
                if (hasBounds)
                    stampedBounds[path] = pathBounds;
                else
                    stampedBounds.Remove(path);
            }

            if (pathPaint == null)
                pathPaint = new byte[resolution * resolution * PaintSlotCount];
            bool anyPaint = false;
            float spacing = Spacing;
            Span<float> slotCoverage = stackalloc float[PaintSlotCount];

            for (int z = area.yMin; z < area.yMax; z++)
            {
                for (int x = area.xMin; x < area.xMax; x++)
                {
                    int local = (z - area.yMin) * areaWidth + (x - area.xMin);
                    if (nearest[local].centreline < 0)
                        continue;
                    int index = z * resolution + x;

                    Candidate first = MakeCandidate(nearest[local]);
                    Candidate blended = first;
                    // 1 is all the nearest path, 0 all the second; only junctions fall in between
                    float mix = 1f;
                    Candidate second = default;
                    bool hasSecond = secondNearest[local].centreline >= 0;
                    if (hasSecond)
                    {
                        second = MakeCandidate(secondNearest[local]);
                        float blend = Mathf.Max(first.path.JunctionBlend, second.path.JunctionBlend, 1e-3f);
                        // polynomial smooth minimum: the two distance fields merge over Blend metres, rounding the corner where the paths meet into a worn-out patch
                        mix = Mathf.Clamp01(0.5f + 0.5f * (second.distance - first.distance) / blend);
                        blended.distance = Mathf.Lerp(second.distance, first.distance, mix) - blend * mix * (1f - mix);
                        blended.section = LerpSection(second.section, first.section, mix);
                        blended.gradedHeight = Mathf.Lerp(second.gradedHeight, first.gradedHeight, mix);
                    }

                    // one noise shared by carve and paint, so the dirt edge and the cut edge wander together and dirt never ends up on the bank
                    float noise = Mathf.PerlinNoise(x * spacing / EdgeNoiseWavelength, z * spacing / EdgeNoiseWavelength) * 2f - 1f;
                    float sampleX = x * spacing;
                    float sampleZ = z * spacing;
                    float naturalHeight = heights[index];
                    slotCoverage.Clear();

                    // two splines of one path share every setting, so only different paths need their results crossfaded
                    bool crossfade = hasSecond && mix < 1f && second.path != first.path;
                    float height = Stamp(first.path, blended, naturalHeight, noise, sampleX, sampleZ, crossfade ? mix : 1f, slotCoverage);
                    // each path keeps its own depth, softness and slot; the blended shape is shared, and their results crossfade
                    if (crossfade)
                        height = Mathf.Lerp(Stamp(second.path, blended, naturalHeight, noise, sampleX, sampleZ, 1f - mix, slotCoverage), height, mix);
                    heights[index] = Mathf.Clamp(height, MinHeight, MaxHeight);

                    for (int slot = 0; slot < PaintSlotCount; slot++)
                    {
                        if (slotCoverage[slot] <= 0f)
                            continue;
                        pathPaint[index * PaintSlotCount + slot] = (byte)Mathf.RoundToInt(Mathf.Clamp01(slotCoverage[slot]) * 255f);
                        anyPaint = true;
                    }
                }
            }

            // a full stamp that painted nothing frees the paint; a partial one can't tell, since paint outside the area is still there
            bool wholeTerrain = area.xMin == 0 && area.yMin == 0 && area.xMax == resolution && area.yMax == resolution;
            if (wholeTerrain && !anyPaint)
                pathPaint = null;
        }

        // one path's carve and paint over the blended shape; paint goes into the slots weighted by this path's share of the junction
        float Stamp(SagaPath path, in Candidate shape, float naturalHeight, float noise, float sampleX, float sampleZ, float weight, Span<float> slotCoverage)
        {
            float wobbledDistance = Mathf.Max(0f, shape.distance + noise * path.EdgeNoise);

            // cut-and-fill: pulled level to the graded centreline first, so the path doesn't tilt with the hillside, then dug down
            float bed = path.BedWeight(wobbledDistance, shape.section);
            float height = Mathf.Lerp(naturalHeight, shape.gradedHeight, bed) - path.CarveDepth(wobbledDistance, shape.section);

            slotCoverage[path.PaintSlot] += weight * BreakUp(path.Coverage(wobbledDistance, shape.section), sampleX, sampleZ, DirtPatchSeed, path.Breakup);
            if (path.HasShoulder)
                slotCoverage[path.ShoulderSlot] += weight * BreakUp(path.ShoulderCoverage(wobbledDistance, shape.section), sampleX, sampleZ, ShoulderPatchSeed, path.Breakup);
            return height;
        }

        Candidate MakeCandidate(Claim claim)
        {
            StampedCentreline stamped = stampedCentrelines[claim.centreline];
            SagaPath path = stamped.path;
            int segment = Mathf.Min((int)claim.along, stamped.points.Length - 2);
            float fraction = claim.along - segment;

            // uphill-ness of this sample's side: positive on the cut bank, negative on the fill bank
            float lean = Lerp(stamped.bankLeans, segment, fraction) * (claim.signedDistance >= 0f ? 1f : -1f);
            float asymmetry = path.BankAsymmetry;
            return new Candidate
            {
                path = path,
                distance = Mathf.Abs(claim.signedDistance),
                gradedHeight = Lerp(stamped.gradedHeights, segment, fraction),
                section = new SagaPath.Section
                {
                    halfWidth = Lerp(stamped.halfWidths, segment, fraction),
                    // the cut bank steepens by shrinking, the fill bank spreads out further
                    bankWidth = path.BankWidth * (lean > 0f ? 1f - CutBankShrink * asymmetry * lean : 1f - asymmetry * lean),
                    depthScale = Lerp(stamped.depthScales, segment, fraction),
                    shoulderScale = Lerp(stamped.shoulderScales, segment, fraction),
                },
            };
        }

        static SagaPath.Section LerpSection(in SagaPath.Section from, in SagaPath.Section to, float mix)
        {
            return new SagaPath.Section
            {
                halfWidth = Mathf.Lerp(from.halfWidth, to.halfWidth, mix),
                bankWidth = Mathf.Lerp(from.bankWidth, to.bankWidth, mix),
                depthScale = Mathf.Lerp(from.depthScale, to.depthScale, mix),
                shoulderScale = Mathf.Lerp(from.shoulderScale, to.shoulderScale, mix),
            };
        }

        // the natural ground, bilinear like SampleHeight; paths measure against this so restamping never grades a path against its own earlier cut
        float SampleNaturalHeight(float localX, float localZ)
        {
            if (naturalHeights == null)
                return SampleHeight(localX, localZ);
            float gridX = Mathf.Clamp(localX / Spacing, 0f, resolution - 1);
            float gridZ = Mathf.Clamp(localZ / Spacing, 0f, resolution - 1);
            int cornerX = Mathf.Min((int)gridX, resolution - 2);
            int cornerZ = Mathf.Min((int)gridZ, resolution - 2);
            float fractionX = gridX - cornerX;
            float fractionZ = gridZ - cornerZ;
            int corner = cornerZ * resolution + cornerX;
            float near = Mathf.Lerp(naturalHeights[corner], naturalHeights[corner + 1], fractionX);
            float far = Mathf.Lerp(naturalHeights[corner + resolution], naturalHeights[corner + resolution + 1], fractionX);
            return Mathf.Lerp(near, far, fractionZ);
        }

        // reads the natural ground along and across a centreline: graded height, how steeply it climbs, and which side is uphill
        StampedCentreline MeasureCentreline(SagaPath path, List<Vector2> points, float[] builtHalfWidths, float[] tapers)
        {
            int count = points.Count;
            float pathLength = 0f;
            for (int i = 1; i < count; i++)
                pathLength += Vector2.Distance(points[i - 1], points[i]);
            float step = Mathf.Max(pathLength / (count - 1), 1e-3f);

            var rawHeights = new float[count];
            for (int i = 0; i < count; i++)
                rawHeights[i] = SampleNaturalHeight(points[i].x, points[i].y);

            var stamped = new StampedCentreline
            {
                path = path,
                points = points.ToArray(),
                // keeps the climb and removes the bumps
                gradedHeights = SagaPath.BoxBlur(rawHeights, Mathf.RoundToInt(path.GradeLength * 0.5f / step)),
                halfWidths = new float[count],
                depthScales = new float[count],
                shoulderScales = new float[count],
                bankLeans = new float[count],
            };

            for (int i = 0; i < count; i++)
            {
                int before = Mathf.Max(i - 1, 0);
                int after = Mathf.Min(i + 1, count - 1);
                Vector2 span = points[after] - points[before];
                float spanLength = Mathf.Max(span.magnitude, 1e-3f);

                // erosion follows the graded climb, so a single bump doesn't dig a hole
                float gradient = Mathf.Abs(stamped.gradedHeights[after] - stamped.gradedHeights[before]) / spanLength;
                float erosion = path.SlopeErosion * Mathf.Clamp01(gradient / SteepGradient);
                stamped.depthScales[i] = tapers[i] * (1f + erosion);
                stamped.halfWidths[i] = builtHalfWidths[i] * Mathf.Max(1f - ErosionNarrowing * erosion, 0.5f);
                stamped.shoulderScales[i] = tapers[i];

                // the natural ground just past each bank, compared across the path, says which side is uphill
                Vector2 left = new Vector2(-span.y, span.x) / spanLength;
                float probe = stamped.halfWidths[i] + path.BankWidth;
                Vector2 leftProbe = points[i] + left * probe;
                Vector2 rightProbe = points[i] - left * probe;
                float crossSlope = (SampleNaturalHeight(leftProbe.x, leftProbe.y) - SampleNaturalHeight(rightProbe.x, rightProbe.y)) / (2f * probe);
                stamped.bankLeans[i] = Mathf.Clamp(crossSlope / SteepCrossSlope, -1f, 1f);
            }
            return stamped;
        }

        // pushes partial coverage up or down by noise, so patches break off as islands instead of the edge only shifting sideways
        static float BreakUp(float coverage, float sampleX, float sampleZ, Vector2 seed, float strength)
        {
            // 1 at half coverage, 0 at none or full, so the solid bed and the untouched ground stay as they are
            float transition = 4f * coverage * (1f - coverage);
            float patches = Mathf.PerlinNoise(sampleX / PatchWavelength + seed.x, sampleZ / PatchWavelength + seed.y) * 2f - 1f;
            return Mathf.Clamp01(coverage + patches * strength * transition);
        }

        static float Lerp(float[] values, int segment, float fraction)
        {
            return Mathf.Lerp(values[segment], values[segment + 1], fraction);
        }

        // visits only the samples near each segment and inside the area, so the cost follows the path's area instead of the terrain's
        void RasterizeCentreline(StampedCentreline stamped, short centrelineIndex, RectInt area, Claim[] nearest, Claim[] secondNearest)
        {
            float spacing = Spacing;
            float outerReach = stamped.path.OuterReach + stamped.path.JunctionBlend;
            int areaWidth = area.width;
            Vector2[] points = stamped.points;
            for (int segment = 0; segment < points.Length - 1; segment++)
            {
                Vector2 start = points[segment];
                Vector2 end = points[segment + 1];
                Vector2 along = end - start;
                float lengthSquared = along.sqrMagnitude;
                // this segment's own width, so a narrow stretch doesn't scan the area a wide one needs
                float reach = Mathf.Max(stamped.halfWidths[segment], stamped.halfWidths[segment + 1]) + outerReach;

                int minX = Mathf.Max(area.xMin, Mathf.FloorToInt((Mathf.Min(start.x, end.x) - reach) / spacing));
                int maxX = Mathf.Min(area.xMax - 1, Mathf.CeilToInt((Mathf.Max(start.x, end.x) + reach) / spacing));
                int minZ = Mathf.Max(area.yMin, Mathf.FloorToInt((Mathf.Min(start.y, end.y) - reach) / spacing));
                int maxZ = Mathf.Min(area.yMax - 1, Mathf.CeilToInt((Mathf.Max(start.y, end.y) + reach) / spacing));

                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        var sample = new Vector2(x * spacing, z * spacing);
                        // where the sample projects onto the segment, clamped so samples past the ends measure to the endpoint; two coincident knots give a zero-length segment that measures to its start
                        float fraction = lengthSquared > 1e-8f ? Mathf.Clamp01(Vector2.Dot(sample - start, along) / lengthSquared) : 0f;
                        Vector2 offset = sample - (start + along * fraction);
                        float distance = offset.magnitude;
                        if (distance > reach)
                            continue;
                        // the 2D cross product's sign says which side of the segment the sample is on
                        float side = along.x * offset.y - along.y * offset.x >= 0f ? 1f : -1f;
                        var claim = new Claim { signedDistance = distance * side, along = segment + fraction, centreline = centrelineIndex };
                        Offer(claim, (z - area.yMin) * areaWidth + (x - area.xMin), nearest, secondNearest);
                    }
                }
            }
        }

        // keeps the nearest claim and the nearest from a different centreline; a centreline only ever holds one of the two places
        static void Offer(Claim claim, int local, Claim[] nearest, Claim[] secondNearest)
        {
            float distance = Mathf.Abs(claim.signedDistance);
            ref Claim first = ref nearest[local];
            ref Claim second = ref secondNearest[local];
            if (first.centreline == claim.centreline)
            {
                if (distance < Mathf.Abs(first.signedDistance))
                    first = claim;
                return;
            }
            if (first.centreline < 0 || distance < Mathf.Abs(first.signedDistance))
            {
                second = first;
                first = claim;
                return;
            }
            if (second.centreline == claim.centreline)
            {
                if (distance < Mathf.Abs(second.signedDistance))
                    second = claim;
                return;
            }
            if (second.centreline < 0 || distance < Mathf.Abs(second.signedDistance))
                second = claim;
        }
    }
}
