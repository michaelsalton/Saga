using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.Splines.Interpolators;

namespace Saga.World
{
    // stamps a worn path along every spline in a container into a terrain's composed height and paint; the terrain reads only what Build captured, so spline and setting edits stay inert until then
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Path")]
    public class SagaPath : MonoBehaviour
    {
        // the key the width points are stored under on each spline, so they travel with the spline itself
        public const string WidthDataKey = "Saga Path Width";
        // a bend this tight or tighter gets the full Corner Cutting; gentler bends get proportionally less
        const float TightBendRadius = 6f;
        // metres the bend measure is averaged over, so sampling jitter between knots doesn't read as bends
        const float BendSmoothing = 4f;

        [Serializable]
        public struct Profile
        {
            [Header("Shape")]
            [Tooltip("Metres of fully worn ground across the path, before width points scale it.")]
            [Min(0.1f)] public float pathWidth;

            [Tooltip("Metres the path bed sits below the leveled ground.")]
            [Min(0f)] public float pathDepth;

            [Tooltip("Metres beyond each edge over which the cut eases back into the untouched terrain. Too small and the path ends in a step.")]
            [Min(0.05f)] public float bankWidth;

            [Tooltip("Metres of path the height is averaged over. Longer smooths out more bumps; the path still climbs with the hill.")]
            [Min(0f)] public float gradeLength;

            [Header("Along The Path")]
            [Tooltip("Metres over which the path narrows to nothing at its start, so it fades in instead of ending in a round cap. Ignored on closed splines.")]
            [Min(0f)] public float startTaper;

            [Tooltip("Metres over which the path narrows to nothing at its end.")]
            [Min(0f)] public float endTaper;

            [Tooltip("Metres the inside edge spreads into a tight bend, the way walkers cut corners. The outside edge stays put.")]
            [Min(0f)] public float cornerCutting;

            [Tooltip("Metres over which this path merges with another where they meet or cross, rounding the junction into a worn patch instead of a crease. The larger of the two paths' values is used.")]
            [Min(0f)] public float junctionBlend;

            [Header("Slope")]
            [Tooltip("How much steep stretches erode: deeper and narrower where the path climbs, as runoff would wear it. 0 is the same everywhere.")]
            [Range(0f, 2f)] public float slopeErosion;

            [Tooltip("On a hillside, how much steeper the uphill (cut) bank is than the downhill (fill) bank. 0 makes them match.")]
            [Range(0f, 1f)] public float bankAsymmetry;

            [Header("Tracks")]
            [Tooltip("Metres the tracks sink below the path bed.")]
            [Min(0f)] public float trackDepth;

            [Tooltip("Metres between the two tracks' centres. 0 makes one worn groove down the middle.")]
            [Min(0f)] public float trackSpacing;

            [Tooltip("Metres from a track's centre to where it fades out. Below about two terrain samples (~1 m at 1 km and 2049) the heightmap can't draw it and it smears.")]
            [Min(0.1f)] public float trackWidth;

            [Header("Paint")]
            [Tooltip("The terrain paint slot the path's dirt fills. Slot 2 lies over slot 1, so use 2 when the path has a shoulder. Give that slot a material on the terrain, and set its density low on Saga Grass to keep grass off the path.")]
            [Range(1, SagaTerrainData.PaintSlotCount)] public int paintSlot;

            [Tooltip("Metres inside the path's edge over which the paint fades out. Breakup and the paint material's height blend only act inside this fade, so wider gives them room to break the edge up.")]
            [Min(0.01f)] public float edgeSoftness;

            [Tooltip("Metres the edge wanders in and out. Paint and carve wander together.")]
            [Min(0f)] public float edgeNoise;

            [Tooltip("How strongly patches break off the edge: dirt islands outside it, grass islands inside. Acts only within the edge fades, so pair it with a wide Edge Softness. 0 is a smooth fade.")]
            [Range(0f, 2f)] public float breakup;

            [Header("Shoulder")]
            [Tooltip("Metres of worn grass beyond each edge of the dirt, painted into the other slot. Needs the dirt on slot 2, since slot 2 lies over slot 1 and a shoulder on top would hide the dirt. 0 turns it off.")]
            [Min(0f)] public float shoulderWidth;

            [Tooltip("Metres inside the shoulder's outer edge over which it fades into the untouched terrain.")]
            [Min(0.01f)] public float shoulderSoftness;

            public static Profile Default => new Profile
            {
                pathWidth = 2f,
                pathDepth = 0.15f,
                bankWidth = 1.5f,
                gradeLength = 6f,
                startTaper = 3f,
                endTaper = 3f,
                cornerCutting = 1f,
                junctionBlend = 3f,
                slopeErosion = 0.5f,
                bankAsymmetry = 0.5f,
                trackDepth = 0.1f,
                trackSpacing = 0f,
                trackWidth = 0.75f,
                paintSlot = 2,
                edgeSoftness = 1.2f,
                edgeNoise = 0.3f,
                breakup = 0.8f,
                shoulderWidth = 1.5f,
                shoulderSoftness = 1f,
            };
        }

        // the path's cross-section at one point, after width points, taper, bends and slope have shaped it
        public struct Section
        {
            public float halfWidth;
            public float bankWidth;
            public float depthScale;
            public float shoulderScale;
        }

        // one spline as Build sampled it: world X and Z already pushed into bends, and per point the half-width and the end taper
        [Serializable]
        public class Centreline
        {
            public Vector2[] points;
            public float[] halfWidths;
            public float[] tapers;
        }

        // one spline sampled straight off the curve, before tapers and bends; every spline is sampled first so each one's ends can be checked against the others
        class RawLine
        {
            public Vector2[] points;
            public float[] widthScales;
            public float length;
            public float spacing;
            public bool closed;
        }

        [Tooltip("The spline to follow. Defaults to one on this GameObject. Only its X and Z are used; height comes from the terrain, so knots don't have to sit on the ground.")]
        [SerializeField] SplineContainer container;

        [Tooltip("The terrain to stamp. Moving the terrain doesn't restamp; use Recompose and Rebuild on it afterwards.")]
        [SerializeField] SagaTerrain terrain;

        [SerializeField] Profile profile = Profile.Default;

        // what the terrain stamps: captured by Build and saved with the scene, so play mode and player builds use the last built path
        [SerializeField, HideInInspector] SagaTerrain builtTerrain;
        [SerializeField, HideInInspector] Profile builtProfile;
        [SerializeField, HideInInspector] List<Centreline> builtCentrelines = new List<Centreline>();
        // a fingerprint of the knots, width points and transform at Build, so the inspector can tell the spline has moved since
        [SerializeField, HideInInspector] uint builtSplineSignature;

        SagaTerrainData registeredData;

        public SplineContainer Container => container;
        public Profile CurrentProfile => profile;
        public bool CanStamp => builtTerrain != null && builtCentrelines.Count > 0 && isActiveAndEnabled;
        public int CentrelineCount => builtCentrelines.Count;
        public int PaintSlot => builtProfile.paintSlot - 1;
        public float BankWidth => builtProfile.bankWidth;
        public float GradeLength => builtProfile.gradeLength;
        public float SlopeErosion => builtProfile.slopeErosion;
        public float BankAsymmetry => builtProfile.bankAsymmetry;
        public float EdgeNoise => builtProfile.edgeNoise;
        public float Breakup => builtProfile.breakup;
        public float JunctionBlend => builtProfile.junctionBlend;
        public SagaTerrain CurrentTerrain => terrain;
        // the live spline's fingerprint and the one last built, so a preview can tell when to retrace
        public uint CurrentSplineSignature => SplineSignature();
        public uint BuiltSplineSignature => builtSplineSignature;
        // the shoulder only works under the dirt, so it's off unless the dirt is on the top slot
        public bool HasShoulder => builtProfile.shoulderWidth > 0f && PaintSlot == SagaTerrainData.PaintSlotCount - 1;
        public int ShoulderSlot => 0;
        // the shoulder setting is in place but can't draw, so the inspector can say why
        public bool ShoulderBlocked => profile.shoulderWidth > 0f && profile.paintSlot != SagaTerrainData.PaintSlotCount;
        // how far past a point's half-width anything can reach: the widest a fill bank gets, or the shoulder, plus noise
        public float OuterReach => Mathf.Max(builtProfile.bankWidth * (1f + builtProfile.bankAsymmetry), HasShoulder ? builtProfile.shoulderWidth : 0f) + builtProfile.edgeNoise;

        public bool NeedsBuild => terrain != builtTerrain || !profile.Equals(builtProfile) || SplineSignature() != builtSplineSignature;

        void OnEnable()
        {
            if (container == null) container = GetComponent<SplineContainer>();
            // enabling has to stamp: the built path is part of the terrain whenever this component is on
            Register();
        }

        void OnDisable()
        {
            Unregister();
        }

        void Update()
        {
            // picks up the built terrain being handed a different data asset
            Register();
            if (registeredData != null) registeredData.FlushPathRebuild();
        }

        // the width points on a spline, created on first use; values multiply Path Width
        public static SplineData<float> GetOrCreateWidthData(Spline spline)
        {
            if (spline.TryGetFloatData(WidthDataKey, out SplineData<float> widths)) return widths;
            widths = spline.GetOrCreateFloatData(WidthDataKey);
            // the first point added takes this, so it starts at the path's own width
            widths.DefaultValue = 1f;
            // metres from the start, so extending the spline's end leaves existing points where they are
            widths.PathIndexUnit = PathIndexUnit.Distance;
            return widths;
        }

        public void Build()
        {
            builtTerrain = terrain;
            builtProfile = profile;
            builtSplineSignature = SplineSignature();
            builtCentrelines.Clear();

            // one point per height sample along the path is as fine as the grid can show
            if (container != null && terrain != null && terrain.Data != null)
                builtCentrelines.AddRange(SampleCentrelines(terrain.Data.Spacing));

            // a changed terrain unregisters from the old data here, which queues the old terrain's restamp
            Register();
            if (registeredData == null) return;
            registeredData.QueuePathRebuild(this);
            // straight away rather than next frame, since the click asked for it
            registeredData.FlushPathRebuild();
        }

        // what Build would capture from the current spline and settings, for the Scene view outline; world X and Z
        public List<Centreline> PreviewCentrelines(float step)
        {
            return container != null ? SampleCentrelines(step) : new List<Centreline>();
        }

        List<Centreline> SampleCentrelines(float step)
        {
            var rawLines = new List<RawLine>();
            for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
                rawLines.Add(SampleRawLine(splineIndex, step));

            IReadOnlyList<SagaPath> otherPaths = terrain != null && terrain.Data != null ? terrain.Data.RegisteredPaths : null;
            // an end this close to another centreline joins it, so it shouldn't fade out there
            float joinRadius = Mathf.Max(profile.pathWidth * 0.5f, 0.25f);

            var centrelines = new List<Centreline>();
            for (int lineIndex = 0; lineIndex < rawLines.Count; lineIndex++)
            {
                RawLine rawLine = rawLines[lineIndex];
                if (rawLine == null) continue;
                // a closed loop has no ends to fade
                bool taperStart = !rawLine.closed && !IsJoined(rawLine.points[0], lineIndex, rawLines, otherPaths, joinRadius);
                bool taperEnd = !rawLine.closed && !IsJoined(rawLine.points[rawLine.points.Length - 1], lineIndex, rawLines, otherPaths, joinRadius);
                centrelines.Add(Shape(rawLine, taperStart, taperEnd));
            }
            return centrelines;
        }

        RawLine SampleRawLine(int splineIndex, float step)
        {
            Spline spline = container.Splines[splineIndex];
            float length = container.CalculateLength(splineIndex);
            if (length <= 0f) return null;

            int pointCount = Mathf.Max(2, Mathf.CeilToInt(length / step) + 1);
            bool hasWidths = spline.TryGetFloatData(WidthDataKey, out SplineData<float> widths) && widths.Count > 0;
            var rawLine = new RawLine
            {
                points = new Vector2[pointCount],
                widthScales = new float[pointCount],
                length = length,
                spacing = length / (pointCount - 1),
                closed = spline.Closed,
            };
            for (int i = 0; i < pointCount; i++)
            {
                // the package's spline t is already distance-normalized, so even t steps are even metres
                float splineT = i / (float)(pointCount - 1);
                container.Evaluate(splineIndex, splineT, out float3 position, out float3 _, out float3 _);
                rawLine.points[i] = new Vector2(position.x, position.z);
                rawLine.widthScales[i] = hasWidths ? Mathf.Max(0f, widths.Evaluate(spline, splineT, PathIndexUnit.Normalized, new LerpFloat())) : 1f;
            }
            return rawLine;
        }

        // linked knots sit at the same spot, and a T-junction end sits on the other line, so distance alone catches both, across containers too
        bool IsJoined(Vector2 end, int lineIndex, List<RawLine> rawLines, IReadOnlyList<SagaPath> otherPaths, float joinRadius)
        {
            for (int otherIndex = 0; otherIndex < rawLines.Count; otherIndex++)
            {
                if (otherIndex == lineIndex || rawLines[otherIndex] == null) continue;
                if (DistanceToPolyline(rawLines[otherIndex].points, end) <= joinRadius) return true;
            }
            if (otherPaths == null) return false;
            foreach (SagaPath otherPath in otherPaths)
            {
                if (otherPath == null || otherPath == this || !otherPath.CanStamp) continue;
                // the other path as it was last built, since that is what the terrain shows
                foreach (Centreline centreline in otherPath.builtCentrelines)
                {
                    if (DistanceToPolyline(centreline.points, end) <= joinRadius) return true;
                }
            }
            return false;
        }

        static float DistanceToPolyline(Vector2[] points, Vector2 point)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector2 along = points[i + 1] - points[i];
                float lengthSquared = along.sqrMagnitude;
                float fraction = lengthSquared > 1e-8f ? Mathf.Clamp01(Vector2.Dot(point - points[i], along) / lengthSquared) : 0f;
                nearest = Mathf.Min(nearest, Vector2.Distance(point, points[i] + along * fraction));
            }
            return nearest;
        }

        Centreline Shape(RawLine rawLine, bool taperStart, bool taperEnd)
        {
            Vector2[] sampled = rawLine.points;
            float[] widthScales = rawLine.widthScales;
            int pointCount = sampled.Length;
            float spacing = rawLine.spacing;
            float[] curvature = BoxBlur(Curvature(sampled, spacing), Mathf.RoundToInt(BendSmoothing * 0.5f / spacing));

            var centreline = new Centreline
            {
                points = new Vector2[pointCount],
                halfWidths = new float[pointCount],
                tapers = new float[pointCount],
            };
            for (int i = 0; i < pointCount; i++)
            {
                float distanceAlong = i * spacing;
                float startFade = taperStart ? Taper(distanceAlong, profile.startTaper) : 1f;
                float endFade = taperEnd ? Taper(rawLine.length - distanceAlong, profile.endTaper) : 1f;
                float taper = startFade * endFade;

                // tighter bends get cut more; the inside edge moves in by the full amount while the outside edge stays, so the centre shifts by half and the width grows by half on each side
                float cut = profile.cornerCutting * Mathf.Clamp01(Mathf.Abs(curvature[i]) * TightBendRadius);
                Vector2 direction = Direction(sampled, i);
                var left = new Vector2(-direction.y, direction.x);
                // positive curvature turns left, so the inside of the bend is on the left
                float inside = Mathf.Sign(curvature[i]);

                centreline.points[i] = sampled[i] + left * (inside * cut * 0.5f);
                centreline.halfWidths[i] = (profile.pathWidth * 0.5f * widthScales[i] + cut * 0.5f) * taper;
                centreline.tapers[i] = taper;
            }
            return centreline;
        }

        // signed turning per metre: radians the direction swings between neighbouring segments, divided by their spacing; positive turns left
        static float[] Curvature(Vector2[] points, float spacing)
        {
            var curvature = new float[points.Length];
            for (int i = 1; i < points.Length - 1; i++)
                curvature[i] = Vector2.SignedAngle(points[i] - points[i - 1], points[i + 1] - points[i]) * Mathf.Deg2Rad / spacing;
            return curvature;
        }

        // central difference, falling back to one side at the ends
        static Vector2 Direction(Vector2[] points, int index)
        {
            Vector2 span = points[Mathf.Min(index + 1, points.Length - 1)] - points[Mathf.Max(index - 1, 0)];
            return span.sqrMagnitude > 1e-8f ? span.normalized : Vector2.up;
        }

        static float Taper(float distanceFromEnd, float taperLength)
        {
            return taperLength > 0f ? Mathf.SmoothStep(0f, 1f, distanceFromEnd / taperLength) : 1f;
        }

        // a running-sum box blur; the window shrinks at the ends instead of reading past them
        public static float[] BoxBlur(IReadOnlyList<float> values, int halfWindow)
        {
            int count = values.Count;
            var blurred = new float[count];
            var runningSum = new float[count + 1];
            for (int i = 0; i < count; i++)
                runningSum[i + 1] = runningSum[i] + values[i];
            halfWindow = Mathf.Max(0, halfWindow);
            for (int i = 0; i < count; i++)
            {
                int first = Mathf.Max(0, i - halfWindow);
                int last = Mathf.Min(count - 1, i + halfWindow);
                blurred[i] = (runningSum[last + 1] - runningSum[first]) / (last - first + 1);
            }
            return blurred;
        }

        // knots, tangents, width points, closed flags and the container's transform: everything that changes what Build would capture
        uint SplineSignature()
        {
            if (container == null) return 0u;
            uint signature = math.hash((float4x4)container.transform.localToWorldMatrix);
            foreach (Spline spline in container.Splines)
            {
                signature = signature * 31u + (spline.Closed ? 1u : 0u);
                foreach (BezierKnot knot in spline.Knots)
                {
                    signature = signature * 31u + math.hash(knot.Position);
                    signature = signature * 31u + math.hash(knot.TangentIn);
                    signature = signature * 31u + math.hash(knot.TangentOut);
                    signature = signature * 31u + math.hash(knot.Rotation.value);
                }
                if (!spline.TryGetFloatData(WidthDataKey, out SplineData<float> widths)) continue;
                signature = signature * 31u + (uint)widths.PathIndexUnit;
                foreach (DataPoint<float> point in widths)
                    signature = signature * 31u + math.hash(new float2(point.Index, point.Value));
            }
            return signature;
        }

        void Register()
        {
            SagaTerrainData data = builtTerrain != null ? builtTerrain.Data : null;
            if (data == registeredData) return;
            Unregister();
            registeredData = data;
            if (registeredData != null) registeredData.AddPath(this);
        }

        void Unregister()
        {
            if (registeredData != null) registeredData.RemovePath(this);
            registeredData = null;
        }

        // a built centreline in the terrain data's space, metres from its minimum corner along X and Z
        public void GetCentreline(int index, float terrainSize, List<Vector2> points)
        {
            points.Clear();
            // the terrain is centred on its transform and never rotated or scaled, so its position alone locates the corner
            Vector3 terrainCentre = builtTerrain.transform.position;
            var terrainCorner = new Vector2(terrainCentre.x - terrainSize * 0.5f, terrainCentre.z - terrainSize * 0.5f);
            foreach (Vector2 point in builtCentrelines[index].points)
                points.Add(point - terrainCorner);
        }

        public float[] GetHalfWidths(int index) => builtCentrelines[index].halfWidths;
        public float[] GetTapers(int index) => builtCentrelines[index].tapers;

        // 1 across the bed, easing to 0 across the bank; how strongly the ground is pulled level and dug down
        public float BedWeight(float distance, in Section section)
        {
            return 1f - Mathf.SmoothStep(0f, 1f, (distance - section.halfWidth) / section.bankWidth);
        }

        // metres to lower the leveled ground at this distance from the centreline
        public float CarveDepth(float distance, in Section section)
        {
            float bed = BedWeight(distance, section);
            // unsigned distance works because the two tracks mirror each other across the centreline
            float fromTrack = Mathf.Abs(distance - builtProfile.trackSpacing * 0.5f);
            float track = 1f - Mathf.SmoothStep(0f, 1f, fromTrack / builtProfile.trackWidth);
            // tracks are worn into the bed, so a wide spacing can't push them out onto the bank
            return (builtProfile.pathDepth * bed + builtProfile.trackDepth * track * bed) * section.depthScale;
        }

        // painted amount 0-1: solid to edgeSoftness inside the edge, gone at the edge, so the bank stays grassy; narrower than the softness, as at a taper, it never reaches full
        public float Coverage(float distance, in Section section)
        {
            return 1f - Mathf.SmoothStep(0f, 1f, (distance - (section.halfWidth - builtProfile.edgeSoftness)) / builtProfile.edgeSoftness);
        }

        // worn-grass amount 0-1: solid under the dirt and out across the shoulder, fading over shoulderSoftness at its outer edge
        public float ShoulderCoverage(float distance, in Section section)
        {
            float outerEdge = section.halfWidth + builtProfile.shoulderWidth * section.shoulderScale;
            return 1f - Mathf.SmoothStep(0f, 1f, (distance - (outerEdge - builtProfile.shoulderSoftness)) / builtProfile.shoulderSoftness);
        }
    }
}
