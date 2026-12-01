using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Saga.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Saga.World
{
    // drops decal prefabs onto the colliders under a rectangle, at most one per grid cell; instances are saved children, rebuilt in the editor whenever an input or this transform changes
    [ExecuteAlways]
    [AddComponentMenu("Saga/World/Decal Scatter")]
    public class SagaDecalScatter : MonoBehaviour
    {
        [System.Serializable]
        public struct Item
        {
            [Tooltip("A decal made with GameObject > Saga > Decal. A projector on the prefab's root is turned to shoot into the surface; anything else stands upright on it.")]
            public GameObject prefab;

            [Tooltip("Relative chance against the other items. 3 and 1 is 75% and 25%.")]
            [Min(0f)] public float weight;
        }

        [Tooltip("Every child of this GameObject is owned by the scatter and destroyed on rebuild. Hand edits to them don't survive, so place one-off decals elsewhere.")]
        [SerializeField] List<Item> items = new List<Item> { new Item { weight = 1f } };

        [Header("Area")]
        [Tooltip("Metres across on local X and Z, centred on this GameObject. Rays start at its height and go down its -Y, so keep it above the ground.")]
        [SerializeField] Vector2 areaSize = new Vector2(20f, 20f);

        [Tooltip("Metres below this GameObject that rays look for a surface.")]
        [Min(0.1f)]
        [SerializeField] float rayLength = 50f;

        [Tooltip("Rays pass through other layers, so only these receive decals: roads and pavement, say, but not props.")]
        [SerializeField] LayerMask surfaceLayers = ~0;

        [Tooltip("Steepest surface, in degrees from flat, that gets a decal. Keeps puddles off curbs and walls.")]
        [Range(0f, 90f)]
        [SerializeField] float maxSlope = 30f;

        [Header("Distribution")]
        [Tooltip("Metres per grid cell; each cell holds at most one decal. Changing it reshuffles everything, since the cells themselves move.")]
        [Min(0.1f)]
        [SerializeField] float spacing = 4f;

        [Tooltip("Chance each cell gets a decal. Lowering it only removes decals; the ones left keep their prefab, position and rotation.")]
        [Range(0f, 1f)]
        [SerializeField] float fill = 0.5f;

        [Tooltip("How far a decal can wander from its cell's centre, as a fraction of half the cell. 1 reaches the cell's edge, which hides the grid.")]
        [Range(0f, 1f)]
        [SerializeField] float jitter = 1f;

        [Header("Variation")]
        [Tooltip("Degrees of random turn around the surface normal, either way. 180 spins freely.")]
        [Range(0f, 180f)]
        [SerializeField] float yawJitter = 180f;

        [Tooltip("1 stands each decal on the surface normal, 0 keeps it on world up. Decals want 1; on a slope, 0 would project at an angle and stretch.")]
        [Range(0f, 1f)]
        [SerializeField] float alignToSurface = 1f;

        [Tooltip("Multiplier picked between these and applied to each projector's size.")]
        [SerializeField] Vector2 sizeRange = Vector2.one;

        [Tooltip("Same seed, same result. Change it to reroll.")]
        [SerializeField] int seed = 0;

        // inputs and the transform the current children were built from, saved with the scene
        [SerializeField, HideInInspector] string spawnedSignature;

#if UNITY_EDITOR
        bool rebuildQueued;

        void OnEnable() => Undo.undoRedoPerformed += QueueRebuild;

        void OnDisable() => Undo.undoRedoPerformed -= QueueRebuild;

        void OnValidate() => QueueRebuild();

        // moving the area doesn't raise OnValidate, so a drag in the Scene view is caught here
        void Update()
        {
            if (Application.isPlaying || !transform.hasChanged) return;
            transform.hasChanged = false;
            QueueRebuild();
        }

        // objects can't be created inside OnValidate, and a drag changes the transform every frame, so they collapse into one deferred rebuild
        void QueueRebuild()
        {
            if (rebuildQueued) return;
            rebuildQueued = true;
            EditorApplication.delayCall += RebuildIfChanged;
        }

        void RebuildIfChanged()
        {
            rebuildQueued = false;
            // the deferred call can outlive the component, e.g. after removing it or closing the scene
            if (this == null || !isActiveAndEnabled || Application.isPlaying) return;
            if (PrefabUtility.IsPartOfPrefabAsset(this)) return;

            // OnValidate also fires on scene load and recompile; only rebuild when something the layout depends on changed
            string signature = BuildSignature();
            if (signature == spawnedSignature) return;
            spawnedSignature = signature;
            Build(false);
            // changes made without undo don't dirty the scene, so the new children and signature would be silently dropped on save
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }

        // the ground under the area isn't part of the signature, so editing it needs this
        [ContextMenu("Rebuild")]
        void ForceRebuild()
        {
            spawnedSignature = BuildSignature();
            Build(true);
        }

        [ContextMenu("Clear")]
        void ClearWithUndo() => Clear(true);

        string BuildSignature()
        {
            var signature = new StringBuilder();
            signature.Append(areaSize.ToString("R")).Append('|').Append(rayLength.ToString("R")).Append('|').Append(surfaceLayers.value).Append('|').Append(maxSlope.ToString("R"));
            signature.Append('|').Append(spacing.ToString("R")).Append('|').Append(fill.ToString("R")).Append('|').Append(jitter.ToString("R"));
            signature.Append('|').Append(yawJitter.ToString("R")).Append('|').Append(alignToSurface.ToString("R")).Append('|').Append(sizeRange.ToString("R")).Append('|').Append(seed);
            signature.Append('|').Append(transform.position.ToString("R")).Append(transform.rotation.ToString("R"));

            // asset paths stay stable across editor sessions, unlike instance ids
            foreach (Item item in items)
                signature.Append('|').Append(item.prefab == null ? "" : AssetDatabase.GetAssetPath(item.prefab)).Append(':').Append(item.weight.ToString("R"));

            return signature.ToString();
        }

        void Build(bool recordUndo)
        {
            int undoGroup = Undo.GetCurrentGroup();
            Clear(recordUndo);

            float totalWeight = 0f;
            foreach (Item item in items) totalWeight += item.weight;
            if (totalWeight <= 0f) return;
            if (!SagaDecalPlacer.HasOnlyPrefabAssets(items, "Decal Scatter", this)) return;

            // edit-mode moves don't reach the physics scene until synced, so rays would hit where colliders used to be
            Physics.SyncTransforms();

            int cellCountX = Mathf.CeilToInt(areaSize.x / spacing);
            int cellCountZ = Mathf.CeilToInt(areaSize.y / spacing);
            Vector2 halfArea = areaSize * 0.5f;
            float maxSlopeCosine = Mathf.Cos(maxSlope * Mathf.Deg2Rad);

            for (int cellX = 0; cellX < cellCountX; cellX++)
            {
                for (int cellZ = 0; cellZ < cellCountZ; cellZ++)
                {
                    // one generator per cell, so a cell's rolls never depend on how many decals came before it
                    var random = new System.Random(CellSeed(cellX, cellZ));
                    // every roll is drawn even for empty cells, so lowering fill never changes the decals that remain
                    float fillRoll = (float)random.NextDouble();
                    float itemRoll = (float)random.NextDouble() * totalWeight;
                    float jitterRollX = (float)random.NextDouble() * 2f - 1f;
                    float jitterRollZ = (float)random.NextDouble() * 2f - 1f;
                    float yawRoll = (float)random.NextDouble() * 2f - 1f;
                    float sizeRoll = (float)random.NextDouble();
                    if (fillRoll >= fill) continue;

                    GameObject prefab = PickPrefab(itemRoll);
                    if (prefab == null) continue;

                    float localX = -halfArea.x + (cellX + 0.5f) * spacing + jitterRollX * jitter * spacing * 0.5f;
                    float localZ = -halfArea.y + (cellZ + 0.5f) * spacing + jitterRollZ * jitter * spacing * 0.5f;
                    // the last row of cells overhangs the area when spacing doesn't divide it evenly
                    if (Mathf.Abs(localX) > halfArea.x || Mathf.Abs(localZ) > halfArea.y) continue;

                    Vector3 origin = transform.TransformPoint(new Vector3(localX, 0f, localZ));
                    if (!Physics.Raycast(origin, -transform.up, out RaycastHit hit, rayLength, surfaceLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < maxSlopeCosine) continue;

                    Vector3 up = Vector3.Slerp(Vector3.up, hit.normal, alignToSurface).normalized;
                    // the area's own heading as the starting yaw, so Yaw Jitter 0 lines every decal up with the area
                    Vector3 forward = Vector3.ProjectOnPlane(transform.forward, up);
                    if (forward.sqrMagnitude < 1e-8f) forward = Vector3.ProjectOnPlane(transform.right, up);
                    Quaternion rotation = Quaternion.AngleAxis(yawRoll * yawJitter, up) * Quaternion.LookRotation(forward, up);
                    if (SagaDecalOrientation.Projects(prefab)) rotation = SagaDecalOrientation.FromUpright(rotation);

                    // keeps the prefab link so edits to the source prefab still propagate
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, transform);
                    instance.transform.SetPositionAndRotation(hit.point, rotation);

                    // projectors ignore transform scale by default, so size is the lever
                    float sizeMultiplier = Mathf.Lerp(sizeRange.x, sizeRange.y, sizeRoll);
                    foreach (DecalProjector projector in instance.GetComponentsInChildren<DecalProjector>())
                        projector.size = Vector3.Scale(projector.size, new Vector3(sizeMultiplier, sizeMultiplier, 1f));

                    if (recordUndo) Undo.RegisterCreatedObjectUndo(instance, "Decal Scatter");
                }
            }

            // one ctrl+z undoes the whole rebuild instead of one decal at a time
            if (recordUndo) Undo.CollapseUndoOperations(undoGroup);
        }

        // a fixed integer hash; System.HashCode is reseeded every editor session and would reshuffle the layout on each restart
        int CellSeed(int cellX, int cellZ)
        {
            unchecked
            {
                uint hash = (uint)seed;
                hash = hash * 486187739u + (uint)cellX;
                hash = hash * 486187739u + (uint)cellZ;
                // murmur3 finalizer: neighbouring cells would otherwise get consecutive seeds, and System.Random's first rolls from consecutive seeds are correlated
                hash ^= hash >> 16;
                hash *= 0x85ebca6bu;
                hash ^= hash >> 13;
                hash *= 0xc2b2ae35u;
                hash ^= hash >> 16;
                return (int)hash;
            }
        }

        // walks the weights until the roll lands inside one
        GameObject PickPrefab(float itemRoll)
        {
            foreach (Item item in items)
            {
                if (itemRoll < item.weight) return item.prefab;
                itemRoll -= item.weight;
            }
            return items[items.Count - 1].prefab;
        }

        void Clear(bool recordUndo)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                if (recordUndo) Undo.DestroyObjectImmediate(child);
                else DestroyImmediate(child);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 1f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(areaSize.x, 0f, areaSize.y));
            // the ray reach, so it's visible whether the ground is inside it
            Gizmos.DrawLine(Vector3.zero, Vector3.down * rayLength);
        }
#endif
    }
}
