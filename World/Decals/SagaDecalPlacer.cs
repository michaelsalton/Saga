using System.Collections.Generic;
using Saga.Rendering;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Splines;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Saga.World
{
    // bakes decals over a Saga terrain's square from a list of rules; output is saved children grouped by rule and chunk, replaced wholesale on every bake, and chunks far from the camera are switched off in play mode
    [AddComponentMenu("Saga/World/Decal Placer")]
    public class SagaDecalPlacer : MonoBehaviour
    {
        public enum Source { Area, Splines, Anchors }

        public enum AnchorProjection { Down, IntoAnchor }

        // one placement statement ("cracks on asphalt, clumped, never touching"); oil stains and wall grime are two rules, so each keeps its own filters and seed
        [System.Serializable]
        public class Rule
        {
            [Tooltip("Names the rule's output GameObject, and is how Decal Anchors and Decal Exclusions refer to it.")]
            public string name = "Decals";

            [Tooltip("Decals made with GameObject > Saga > Decal, picked by weight.")]
            public List<SagaDecalScatter.Item> decals = new List<SagaDecalScatter.Item> { new SagaDecalScatter.Item { weight = 1f } };

            [Header("Candidates")]
            [Tooltip("Area: a world grid over the placer's whole area. Splines: points along the placer's splines. Anchors: around or under every Decal Anchor that lists this rule.")]
            public Source source = Source.Area;

            [Tooltip("Area: metres per world-space cell, one candidate each; the cells are fixed to the world, so moving or growing the placer's area keeps the decals already inside it. Anchors: metres between candidates along a perimeter, or per cell underneath.")]
            [Min(0.1f)] public float cellSize = 4f;

            [Tooltip("How far a candidate can wander from its slot, as a fraction of half the slot. 1 reaches the slot's edge, which hides the grid.")]
            [Range(0f, 1f)] public float jitter = 1f;

            [Tooltip("Splines: metres between candidates along each spline.")]
            [Min(0.1f)] public float splineSpacing = 3f;

            [Tooltip("Splines: which side of each spline gets candidates, looking along it.")]
            public SplineSide splineSide = SplineSide.Both;

            [Tooltip("Splines: metres from the centre line, picked between these per candidate. Set it around the road's edge for cracks along the kerb.")]
            public Vector2 splineOffset = new Vector2(3f, 4f);

            [Tooltip("Anchors: Down drops each candidate onto the ground below it. Into Anchor casts sideways into the anchor from outside its perimeter, for grime on walls; give the rule Slope Bare 90 so walls pass the slope filter.")]
            public AnchorProjection anchorProjection = AnchorProjection.Down;

            [Tooltip("Anchors, Into Anchor: metres above the anchor box's bottom that the sideways ray travels at. About half the decal's height puts its lower edge at the ground.")]
            [Min(0f)] public float anchorHeight = 0.5f;

            [Header("Surface")]
            [Tooltip("Rays pass through other layers, so only these receive decals: roads and pavement, say, but not roofs or props.")]
            public LayerMask surfaceLayers = ~0;

            [Tooltip("Slope in degrees where decals start thinning.")]
            [Range(0f, 90f)] public float slopeFull = 10f;

            [Tooltip("Slope in degrees where decals are gone.")]
            [Range(0f, 90f)] public float slopeBare = 25f;

            [Tooltip("How many decals each terrain band grows, X = layer 0 (lowest band) to W = layer 3. Only applies where the ray hits a Saga terrain; other surfaces count as 1.")]
            public Vector4 layerDensity = Vector4.one;

            [Tooltip("How many decals each terrain paint slot grows, X = slot 1, Y = slot 2. Painted ground replaces the bands' density with its own, as clutter does.")]
            public Vector2 paintDensity = Vector2.one;

            [Header("Hollows")]
            [Tooltip("Metres from each spot to the ring of ground it's compared against. Sets the size of hollow that counts: small finds dips, large finds gully floors.")]
            [Min(0.1f)] public float hollowRadius = 2f;

            [Tooltip("Metres a spot sits below (or above) its ring where Hollow Density (or Crest Density) applies in full.")]
            [Min(0.01f)] public float hollowDepth = 0.3f;

            [Tooltip("Density multiplier on crests and knolls. 1 ignores them.")]
            [Range(0f, 1f)] public float crestDensity = 1f;

            [Tooltip("Density multiplier in hollows: above 1 gathers puddles where water would pool. Needs Density below 1 for headroom, since a candidate can't become more than one decal. With this and Crest Density both 1 the test is skipped, saving eight rays per candidate.")]
            [Min(0f)] public float hollowDensity = 1f;

            [Header("Distribution")]
            [Tooltip("Share of candidates that become decals where every filter allows full density.")]
            [Range(0f, 1f)] public float density = 0.3f;

            [Tooltip("Metres kept between decals of this rule, measured between pivots. Overlapping decals stack their opacity, so two faint stains become one dark blotch. 0 turns it off.")]
            [Min(0f)] public float minimumSpacing = 0f;

            [Tooltip("Metres across each clump of decals and each bare stretch between them. Real wear gathers in patches; uniform random reads as artificial. 0 turns clumping off.")]
            [Min(0f)] public float clusterSize = 0f;

            [Tooltip("Rough share of the area inside clumps. Rough because Perlin noise isn't evenly spread across 0-1.")]
            [Range(0f, 1f)] public float clusterCoverage = 0.5f;

            [Header("Variation")]
            [Tooltip("Degrees of random turn around the surface normal, either way. 180 spins freely; on walls, 0 keeps the texture's top pointing up the wall.")]
            [Range(0f, 180f)] public float yawJitter = 180f;

            [Tooltip("1 stands each decal on the surface normal, 0 keeps it on world up. Decals want 1; on a slope, 0 would project at an angle and stretch.")]
            [Range(0f, 1f)] public float alignToSurface = 1f;

            [Tooltip("Multiplier picked between these and applied to each projector's size.")]
            public Vector2 sizeRange = new Vector2(0.8f, 1.3f);

            [Tooltip("Same seed, same result. Two rules with the same seed and cell size pick the same candidate spots.")]
            public int seed = 0;
        }

        [System.Serializable]
        struct Chunk
        {
            public GameObject root;
            public Vector3 centre;
            // half the chunk's diagonal, so a chunk counts as near once any corner of it could be
            public float radius;
        }

        [Tooltip("Baked over the whole area in turn, each into its own child GameObject.")]
        [SerializeField] List<Rule> rules = new List<Rule> { new Rule() };

        [Tooltip("Splines that rules with Source set to Splines walk along: roads, paths, kerbs.")]
        [SerializeField] List<SplineContainer> splines = new List<SplineContainer>();

        [Tooltip("The Saga terrain whose square decals are placed over. Rays start above the highest ground it can hold, so this GameObject's position doesn't matter. Roads, buildings and other surfaces inside the square receive decals too, filtered by each rule's Surface Layers.")]
        [SerializeField] SagaTerrain terrain;

        [Tooltip("Metres per output group. Each rule's decals are parented under one GameObject per chunk, which is the unit Cull Distance switches.")]
        [Min(1f)]
        [SerializeField] float chunkSize = 64f;

        [Header("Runtime")]
        [Tooltip("Metres from the camera beyond which whole chunks are switched off in play mode, which takes their decals out of URP's per-frame decal update. 0 keeps every chunk on. Each projector's own Draw Distance still stops it rendering sooner.")]
        [Min(0f)]
        [SerializeField] float cullDistance = 0f;

        [SerializeField, HideInInspector] List<Chunk> chunks = new List<Chunk>();

        // decals don't need frame-exact switching, and testing every chunk every frame would cost more than it saves
        const float CullInterval = 0.25f;
        float nextCullTime;
        Camera cullCamera;

        void Update()
        {
            if (cullDistance <= 0f || Time.time < nextCullTime) return;
            nextCullTime = Time.time + CullInterval;
            if (cullCamera == null) cullCamera = Camera.main;
            if (cullCamera == null) return;

            Vector3 cameraPosition = cullCamera.transform.position;
            // switching off has to be this much farther than switching on, so standing on the boundary doesn't toggle a chunk every test
            float hysteresis = chunkSize * 0.25f;
            foreach (Chunk chunk in chunks)
            {
                if (chunk.root == null) continue;
                float distance = Vector2.Distance(new Vector2(cameraPosition.x, cameraPosition.z), new Vector2(chunk.centre.x, chunk.centre.z)) - chunk.radius;
                bool active = chunk.root.activeSelf;
                if (active && distance > cullDistance + hysteresis) chunk.root.SetActive(false);
                else if (!active && distance < cullDistance) chunk.root.SetActive(true);
            }
        }

#if UNITY_EDITOR
        // mixed into the seed so an area cell, a spline slot and an anchor slot with the same numbers don't share rolls; area mixes nothing, so its seeds match bakes from before splines and anchors existed
        const int SplineSourceTag = 1;
        const int AnchorSourceTag = 2;

        // how far outside the padded perimeter an Into Anchor ray starts, so it never begins inside the wall it's meant to hit
        const float AnchorCastClearance = 1f;

        // a candidate that passed every filter, waiting on the spacing test
        struct Candidate
        {
            public Vector3 position;
            public Vector3 normal;
            public float priority;
            public float itemRoll;
            public float yawRoll;
            public float sizeRoll;
        }

        // what every candidate of one rule is tested against, gathered once per rule
        class BakeContext
        {
            public Rule rule;
            public Vector2 clusterOffset;
            public List<SagaDecalExclusion> exclusions;
            // terrain lookups per hit collider; a big area casts tens of thousands of rays onto a few dozen chunk colliders
            public readonly Dictionary<Collider, SagaTerrain> terrainByCollider = new Dictionary<Collider, SagaTerrain>();
            public readonly List<Candidate> candidates = new List<Candidate>();
        }

        public int RuleCount => rules.Count;

        // every child of the placer is its output, so a bake starts from nothing and never has to match old decals to new ones
        public void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                DestroyImmediate(transform.GetChild(i).gameObject);
            chunks.Clear();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }

        // filled from the terrain at the start of each bake
        Bounds area;

        // metres above the terrain's height range that rays start at, so a kerb or bridge deck on its highest ground still lies below them
        const float RayClearance = 10f;

        float RayTop => area.max.y + RayClearance;

        float RayLength => area.size.y + RayClearance * 2f;

        public int Bake()
        {
            // checked before Clear, so a missing terrain doesn't wipe the last good bake
            if (terrain == null || !terrain.TryGetWorldBounds(out area))
            {
                Debug.LogError("[Saga] Decal Placer needs a built Saga terrain to bake over; its square is the area decals are placed in.", this);
                return 0;
            }

            Clear();
            // edit-mode moves don't reach the physics scene until synced, so rays would hit where colliders used to be
            Physics.SyncTransforms();

            List<SagaDecalAnchor> anchors = InThisScene(FindObjectsByType<SagaDecalAnchor>(FindObjectsSortMode.None));
            List<SagaDecalExclusion> exclusions = InThisScene(FindObjectsByType<SagaDecalExclusion>(FindObjectsSortMode.None));

            int placed = 0;
            try
            {
                for (int ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
                {
                    Rule rule = rules[ruleIndex];
                    if (rule == null) continue;
                    EditorUtility.DisplayProgressBar("Decal Placer", $"Baking {rule.name}", (float)ruleIndex / rules.Count);
                    placed += BakeRule(rule, anchors, exclusions);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            return placed;
        }

        // with several scenes open, another scene's anchors and exclusions belong to that scene's placer
        List<T> InThisScene<T>(T[] found) where T : Component
        {
            var inScene = new List<T>();
            foreach (T component in found)
            {
                if (component.gameObject.scene == gameObject.scene) inScene.Add(component);
            }
            return inScene;
        }

        int BakeRule(Rule rule, List<SagaDecalAnchor> anchors, List<SagaDecalExclusion> exclusions)
        {
            float totalWeight = 0f;
            foreach (SagaDecalScatter.Item item in rule.decals) totalWeight += item.weight;
            if (totalWeight <= 0f) return 0;
            if (!HasOnlyPrefabAssets(rule.decals, $"Rule \"{rule.name}\"", this)) return 0;

            var context = new BakeContext { rule = rule, clusterOffset = ClusterOffset(rule.seed), exclusions = exclusions };
            switch (rule.source)
            {
                case Source.Area: GatherArea(context); break;
                case Source.Splines: GatherSplines(context); break;
                case Source.Anchors: GatherAnchors(context, anchors); break;
            }
            List<Candidate> accepted = rule.minimumSpacing > 0f ? ApplySpacing(context.candidates, rule.minimumSpacing) : context.candidates;

            Transform ruleParent = new GameObject(string.IsNullOrEmpty(rule.name) ? "Decals" : rule.name).transform;
            ruleParent.SetParent(transform, false);
            var chunkParents = new Dictionary<Vector2Int, Transform>();

            int placed = 0;
            foreach (Candidate candidate in accepted)
            {
                GameObject prefab = PickPrefab(rule, candidate.itemRoll * totalWeight);
                if (prefab == null) continue;

                Vector3 up = Vector3.Slerp(Vector3.up, candidate.normal, rule.alignToSurface).normalized;
                // on walls the texture's top follows the wall upward; on the ground world forward is the starting yaw, so Yaw Jitter 0 lines every decal up with the world
                Vector3 forward = Mathf.Abs(up.y) < 0.7f ? Vector3.ProjectOnPlane(Vector3.up, up) : Vector3.ProjectOnPlane(Vector3.forward, up);
                if (forward.sqrMagnitude < 1e-8f) forward = Vector3.ProjectOnPlane(Vector3.right, up);
                Quaternion rotation = Quaternion.AngleAxis(candidate.yawRoll * rule.yawJitter, up) * Quaternion.LookRotation(forward, up);
                if (SagaDecalOrientation.Projects(prefab)) rotation = SagaDecalOrientation.FromUpright(rotation);

                // keeps the prefab link so edits to the source prefab still propagate
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ChunkParent(chunkParents, ruleParent, candidate.position));
                instance.transform.SetPositionAndRotation(candidate.position, rotation);

                // projectors ignore transform scale by default, so size is the lever
                float sizeMultiplier = Mathf.Lerp(rule.sizeRange.x, rule.sizeRange.y, candidate.sizeRoll);
                foreach (DecalProjector projector in instance.GetComponentsInChildren<DecalProjector>())
                    projector.size = Vector3.Scale(projector.size, new Vector3(sizeMultiplier, sizeMultiplier, 1f));
                placed++;
            }
            return placed;
        }

        // InstantiatePrefab returns null for anything that isn't a prefab asset, such as a decal dragged in from the Hierarchy, so the bake would fail one decal in; checked up front so the message names the slot
        internal static bool HasOnlyPrefabAssets(List<SagaDecalScatter.Item> items, string owner, Object context)
        {
            foreach (SagaDecalScatter.Item item in items)
            {
                if (item.prefab == null || PrefabUtility.IsPartOfPrefabAsset(item.prefab)) continue;
                Debug.LogError($"[Saga] {owner}: \"{item.prefab.name}\" is an object in the scene, not a prefab. Drag it from the Hierarchy into the Project window to make a prefab, and put that in the slot instead.", context);
                return false;
            }
            return true;
        }

        // the draws every source shares, in a fixed order after the source's own
        static Candidate DrawRolls(System.Random random)
        {
            return new Candidate
            {
                priority = (float)random.NextDouble(),
                itemRoll = (float)random.NextDouble(),
                yawRoll = (float)random.NextDouble() * 2f - 1f,
                sizeRoll = (float)random.NextDouble(),
            };
        }

        void GatherArea(BakeContext context)
        {
            Rule rule = context.rule;
            int firstCellX = Mathf.FloorToInt(area.min.x / rule.cellSize);
            int lastCellX = Mathf.FloorToInt(area.max.x / rule.cellSize);
            int firstCellZ = Mathf.FloorToInt(area.min.z / rule.cellSize);
            int lastCellZ = Mathf.FloorToInt(area.max.z / rule.cellSize);

            for (int cellX = firstCellX; cellX <= lastCellX; cellX++)
            {
                for (int cellZ = firstCellZ; cellZ <= lastCellZ; cellZ++)
                {
                    // one generator per cell, so a cell's rolls never depend on how many candidates came before it
                    var random = new System.Random(Finish(Mix(Mix((uint)rule.seed, cellX), cellZ)));
                    // every roll is drawn even for rejected cells, so changing one filter never reshuffles the cells it doesn't touch
                    float densityRoll = (float)random.NextDouble();
                    float jitterRollX = (float)random.NextDouble() * 2f - 1f;
                    float jitterRollZ = (float)random.NextDouble() * 2f - 1f;
                    Candidate candidate = DrawRolls(random);

                    float worldX = (cellX + 0.5f + jitterRollX * rule.jitter * 0.5f) * rule.cellSize;
                    float worldZ = (cellZ + 0.5f + jitterRollZ * rule.jitter * 0.5f) * rule.cellSize;
                    TryDrop(context, worldX, worldZ, densityRoll, candidate);
                }
            }
        }

        void GatherSplines(BakeContext context)
        {
            Rule rule = context.rule;
            for (int containerIndex = 0; containerIndex < splines.Count; containerIndex++)
            {
                SplineContainer container = splines[containerIndex];
                if (container == null) continue;
                for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
                {
                    float length = container.CalculateLength(splineIndex);
                    if (length <= 0f) continue;
                    int slotCount = Mathf.Max(1, Mathf.FloorToInt(length / rule.splineSpacing));

                    for (int slot = 0; slot < slotCount; slot++)
                    {
                        // the list position names the spline, so reordering the placer's spline list reshuffles their decals
                        var random = new System.Random(Finish(Mix(Mix(Mix(Mix((uint)rule.seed, SplineSourceTag), containerIndex), splineIndex), slot)));
                        float densityRoll = (float)random.NextDouble();
                        float jitterRoll = (float)random.NextDouble() * 2f - 1f;
                        float sideRoll = (float)random.NextDouble();
                        float offsetRoll = (float)random.NextDouble();
                        Candidate candidate = DrawRolls(random);

                        float distance = Mathf.Clamp((slot + 0.5f + jitterRoll * rule.jitter * 0.5f) * rule.splineSpacing, 0f, length);
                        container.Evaluate(splineIndex, distance / length, out float3 position, out float3 tangent, out float3 _);
                        // flattened, so a climbing road still offsets level to either side
                        Vector3 along = Vector3.ProjectOnPlane(tangent, Vector3.up);
                        if (along.sqrMagnitude < 1e-8f) continue;
                        Vector3 right = Vector3.Cross(Vector3.up, along.normalized);
                        bool left = rule.splineSide == SplineSide.Left || (rule.splineSide == SplineSide.Both && sideRoll < 0.5f);
                        float offset = Mathf.Lerp(rule.splineOffset.x, rule.splineOffset.y, offsetRoll) * (left ? -1f : 1f);
                        Vector3 point = (Vector3)position + right * offset;
                        TryDrop(context, point.x, point.z, densityRoll, candidate);
                    }
                }
            }
        }

        void GatherAnchors(BakeContext context, List<SagaDecalAnchor> anchors)
        {
            Rule rule = context.rule;
            foreach (SagaDecalAnchor anchor in anchors)
            {
                if (!anchor.Lists(rule) || !InsideArea(anchor.transform.position)) continue;
                // anchors have no id that survives an editor restart, so their position to the centimetre seeds them; moving one reshuffles only its own decals
                Vector3Int key = Vector3Int.RoundToInt(anchor.transform.position * 100f);
                uint anchorSeed = Mix(Mix(Mix(Mix((uint)rule.seed, AnchorSourceTag), key.x), key.y), key.z);
                if (anchor.AnchorShape == SagaDecalAnchor.Shape.Underneath) GatherUnderneath(context, anchor, anchorSeed);
                else GatherPerimeter(context, anchor, anchorSeed);
            }
        }

        void GatherPerimeter(BakeContext context, SagaDecalAnchor anchor, uint anchorSeed)
        {
            Rule rule = context.rule;
            Vector3[] corners = anchor.FootprintCorners();
            Vector3 footprintCentre = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f;

            for (int side = 0; side < 4; side++)
            {
                Vector3 start = corners[side];
                Vector3 end = corners[(side + 1) % 4];
                float length = Vector3.Distance(start, end);
                int slotCount = Mathf.FloorToInt(length / rule.cellSize);
                Vector3 outward = Vector3.Cross(Vector3.up, (end - start).normalized);
                // the corner order depends on the anchor's handedness, so the side's normal is checked against the centre instead of assumed
                Vector3 midpoint = (start + end) * 0.5f;
                if (Vector3.Dot(outward, midpoint - footprintCentre) < 0f) outward = -outward;

                for (int slot = 0; slot < slotCount; slot++)
                {
                    var random = new System.Random(Finish(Mix(Mix(anchorSeed, side), slot)));
                    float densityRoll = (float)random.NextDouble();
                    float jitterRoll = (float)random.NextDouble() * 2f - 1f;
                    Candidate candidate = DrawRolls(random);

                    // slots centred along the side, so corners never get two candidates from neighbouring sides
                    float along = (slot + 0.5f + jitterRoll * rule.jitter * 0.5f) / slotCount;
                    Vector3 point = Vector3.Lerp(start, end, along);
                    if (rule.anchorProjection == AnchorProjection.Down)
                    {
                        TryDrop(context, point.x, point.z, densityRoll, candidate);
                        continue;
                    }

                    Vector3 origin = point + Vector3.up * rule.anchorHeight + outward * AnchorCastClearance;
                    // through the clearance, back across the padding, and a metre into the box for walls set back from it
                    float castLength = AnchorCastClearance + anchor.Padding + 1f;
                    TryPlace(context, origin, -outward, castLength, false, densityRoll, candidate);
                }
            }
        }

        void GatherUnderneath(BakeContext context, SagaDecalAnchor anchor, uint anchorSeed)
        {
            Rule rule = context.rule;
            Vector3[] corners = anchor.FootprintCorners();
            Vector3 sideX = corners[1] - corners[0];
            Vector3 sideZ = corners[3] - corners[0];
            int cellCountX = Mathf.Max(1, Mathf.FloorToInt(sideX.magnitude / rule.cellSize));
            int cellCountZ = Mathf.Max(1, Mathf.FloorToInt(sideZ.magnitude / rule.cellSize));

            for (int cellX = 0; cellX < cellCountX; cellX++)
            {
                for (int cellZ = 0; cellZ < cellCountZ; cellZ++)
                {
                    var random = new System.Random(Finish(Mix(Mix(anchorSeed, cellX), cellZ)));
                    float densityRoll = (float)random.NextDouble();
                    float jitterRollX = (float)random.NextDouble() * 2f - 1f;
                    float jitterRollZ = (float)random.NextDouble() * 2f - 1f;
                    Candidate candidate = DrawRolls(random);

                    // cells divide the footprint evenly, so they follow the anchor's rotation instead of the world grid
                    float alongX = (cellX + 0.5f + jitterRollX * rule.jitter * 0.5f) / cellCountX;
                    float alongZ = (cellZ + 0.5f + jitterRollZ * rule.jitter * 0.5f) / cellCountZ;
                    Vector3 point = corners[0] + sideX * alongX + sideZ * alongZ;
                    TryDrop(context, point.x, point.z, densityRoll, candidate);
                }
            }
        }

        // a candidate dropped from the top of the area onto whatever surface lies below it
        void TryDrop(BakeContext context, float worldX, float worldZ, float densityRoll, Candidate candidate)
        {
            var origin = new Vector3(worldX, RayTop, worldZ);
            if (!InsideArea(origin)) return;
            TryPlace(context, origin, Vector3.down, RayLength, true, densityRoll, candidate);
        }

        // runs one candidate through every filter, cheapest first, and keeps it if its density roll clears what's left
        void TryPlace(BakeContext context, Vector3 origin, Vector3 direction, float castLength, bool downward, float densityRoll, Candidate candidate)
        {
            Rule rule = context.rule;
            float density = rule.density * ClusterDensity(rule, origin.x, origin.z, context.clusterOffset);
            if (densityRoll >= density) return;

            if (!Physics.Raycast(origin, direction, out RaycastHit hit, castLength, rule.surfaceLayers, QueryTriggerInteraction.Ignore)) return;
            foreach (SagaDecalExclusion exclusion in context.exclusions)
            {
                if (exclusion != null && exclusion.Blocks(rule, hit.point)) return;
            }

            float slope = Vector3.Angle(hit.normal, Vector3.up);
            float slopeDensity = 1f - Mathf.InverseLerp(rule.slopeFull, Mathf.Max(rule.slopeBare, rule.slopeFull + 1e-3f), slope);
            density *= slopeDensity * GroundDensity(rule, TerrainOf(hit.collider, context.terrainByCollider), hit.point);
            if (densityRoll >= density) return;

            // the ring costs eight more rays, so it runs last; only a downward hit has a ring of ground around it to compare
            if (downward) density *= HollowDensity(rule, hit.point);
            if (densityRoll >= density) return;

            candidate.position = hit.point;
            candidate.normal = hit.normal;
            context.candidates.Add(candidate);
        }

        // clutter's topographic position index, measured with rays so it works on roads and meshes as well as terrain: the ring's mean height minus the centre's, positive in a hollow and negative on a crest, and 0 on an even slope since the ring averages to the centre
        float HollowDensity(Rule rule, Vector3 centre)
        {
            if (rule.crestDensity == 1f && rule.hollowDensity == 1f) return 1f;

            float ringSum = 0f;
            int ringHits = 0;
            for (int tap = 0; tap < 8; tap++)
            {
                // eight taps on one circle, so a gully reads the same whichever way it runs
                float angle = tap * Mathf.PI * 0.25f;
                var origin = new Vector3(centre.x + Mathf.Cos(angle) * rule.hollowRadius, RayTop, centre.z + Mathf.Sin(angle) * rule.hollowRadius);
                if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, RayLength, rule.surfaceLayers, QueryTriggerInteraction.Ignore)) continue;
                ringSum += hit.point.y;
                ringHits++;
            }
            if (ringHits == 0) return 1f;

            float position = Mathf.Clamp((ringSum / ringHits - centre.y) / Mathf.Max(rule.hollowDepth, 1e-3f), -1f, 1f);
            return position >= 0f ? Mathf.Lerp(1f, rule.hollowDensity, position) : Mathf.Lerp(1f, rule.crestDensity, -position);
        }

        bool InsideArea(Vector3 position)
        {
            return position.x >= area.min.x && position.x <= area.max.x && position.z >= area.min.z && position.z <= area.max.z;
        }

        // keeps a candidate only if no other candidate within the spacing outranks it; testing against candidates rather than accepted decals keeps each answer local, so an edit in one spot can't ripple across the map
        static List<Candidate> ApplySpacing(List<Candidate> candidates, float spacing)
        {
            var buckets = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < candidates.Count; i++)
            {
                Vector2Int bucket = BucketOf(candidates[i].position, spacing);
                if (!buckets.TryGetValue(bucket, out List<int> members)) buckets[bucket] = members = new List<int>();
                members.Add(i);
            }

            float spacingSquared = spacing * spacing;
            var accepted = new List<Candidate>();
            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate candidate = candidates[i];
                Vector2Int bucket = BucketOf(candidate.position, spacing);
                bool outranked = false;
                // buckets are one spacing wide, so every point within reach sits in this bucket or one of its eight neighbours
                for (int offsetX = -1; offsetX <= 1 && !outranked; offsetX++)
                {
                    for (int offsetZ = -1; offsetZ <= 1 && !outranked; offsetZ++)
                    {
                        if (!buckets.TryGetValue(new Vector2Int(bucket.x + offsetX, bucket.y + offsetZ), out List<int> members)) continue;
                        foreach (int other in members)
                        {
                            if (other == i) continue;
                            if ((candidates[other].position - candidate.position).sqrMagnitude >= spacingSquared) continue;
                            // the index breaks exact ties, so of two equal neighbours exactly one survives
                            if (candidates[other].priority > candidate.priority || (candidates[other].priority == candidate.priority && other < i))
                            {
                                outranked = true;
                                break;
                            }
                        }
                    }
                }
                if (!outranked) accepted.Add(candidate);
            }
            return accepted;
        }

        static Vector2Int BucketOf(Vector3 position, float bucketSize)
        {
            return new Vector2Int(Mathf.FloorToInt(position.x / bucketSize), Mathf.FloorToInt(position.z / bucketSize));
        }

        static float ClusterDensity(Rule rule, float worldX, float worldZ, Vector2 clusterOffset)
        {
            if (rule.clusterSize <= 0f) return 1f;
            float noise = Mathf.PerlinNoise(worldX / rule.clusterSize + clusterOffset.x, worldZ / rule.clusterSize + clusterOffset.y);
            // Perlin output mostly sits between 0.25 and 0.75, so that span is where coverage moves the threshold
            float threshold = Mathf.Lerp(0.75f, 0.25f, rule.clusterCoverage);
            // a short ramp instead of a hard cut, so clumps thin out at their rims instead of ending on a line
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold - 0.08f, threshold + 0.08f, noise));
        }

        // each seed looks at a different stretch of the noise, so two rules don't clump in the same places
        static Vector2 ClusterOffset(int seed)
        {
            var random = new System.Random(Finish(Mix(Mix((uint)seed, int.MinValue), int.MaxValue)));
            return new Vector2((float)random.NextDouble() * 1000f, (float)random.NextDouble() * 1000f);
        }

        // the same mix SagaClutter's placement shader uses: band density under the unpainted share, plus each paint slot's density over its own share
        static float GroundDensity(Rule rule, SagaTerrain terrain, Vector3 position)
        {
            if (terrain == null) return 1f;
            Vector4 bandWeights = terrain.SampleLayerWeights(position);
            Vector2 paint = terrain.SamplePaint(position);
            // slot 2 lies over slot 1, and both over the bands
            float bandShare = (1f - paint.x) * (1f - paint.y);
            float slot1Share = paint.x * (1f - paint.y);
            float slot2Share = paint.y;
            return Vector4.Dot(bandWeights, rule.layerDensity) * bandShare + slot1Share * rule.paintDensity.x + slot2Share * rule.paintDensity.y;
        }

        static SagaTerrain TerrainOf(Collider collider, Dictionary<Collider, SagaTerrain> terrainByCollider)
        {
            if (!terrainByCollider.TryGetValue(collider, out SagaTerrain terrain))
                terrainByCollider[collider] = terrain = collider.GetComponentInParent<SagaTerrain>();
            return terrain;
        }

        Transform ChunkParent(Dictionary<Vector2Int, Transform> chunkParents, Transform ruleParent, Vector3 position)
        {
            Vector2Int chunkIndex = BucketOf(position, chunkSize);
            if (chunkParents.TryGetValue(chunkIndex, out Transform parent)) return parent;
            parent = new GameObject($"Chunk {chunkIndex.x}, {chunkIndex.y}").transform;
            parent.SetParent(ruleParent, false);
            chunkParents[chunkIndex] = parent;
            chunks.Add(new Chunk
            {
                root = parent.gameObject,
                centre = new Vector3((chunkIndex.x + 0.5f) * chunkSize, position.y, (chunkIndex.y + 0.5f) * chunkSize),
                radius = chunkSize * 0.70710678f,
            });
            return parent;
        }

        // walks the weights until the roll lands inside one
        static GameObject PickPrefab(Rule rule, float itemRoll)
        {
            foreach (SagaDecalScatter.Item item in rule.decals)
            {
                if (itemRoll < item.weight) return item.prefab;
                itemRoll -= item.weight;
            }
            return rule.decals[rule.decals.Count - 1].prefab;
        }

        // one step of a fixed integer hash; System.HashCode is reseeded every editor session and would reshuffle the layout on each restart
        static uint Mix(uint hash, int value)
        {
            unchecked { return hash * 486187739u + (uint)value; }
        }

        // murmur3 finalizer: neighbouring cells would otherwise get consecutive seeds, and System.Random's first rolls from consecutive seeds are correlated
        static int Finish(uint hash)
        {
            unchecked
            {
                hash ^= hash >> 16;
                hash *= 0x85ebca6bu;
                hash ^= hash >> 13;
                hash *= 0xc2b2ae35u;
                hash ^= hash >> 16;
                return (int)hash;
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 1f);
            if (terrain == null || !terrain.TryGetWorldBounds(out Bounds terrainBounds)) return;
            Gizmos.DrawWireCube(terrainBounds.center, terrainBounds.size);
        }
#endif
    }
}
