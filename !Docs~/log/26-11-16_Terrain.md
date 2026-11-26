# Terrain

A custom terrain system for Saga, replacing both Unity Terrain and the old procedural `SagaTerrain` island. This is a plan: it records intent and the reasoning behind each choice, and it will drift from what ships.

## Requirements

| | |
|---|---|
| Size | ~1000 m × 1000 m |
| Camera | First person, ground level, long sightlines across the map |
| Height authoring | Import heightmaps (Gaea / World Machine / any 16-bit source) **and** sculpt by hand with brushes |
| Surface authoring | Paint layers by hand, plus rules (slope, height, etc.) |
| Runtime | Static. Nothing changes after the editor bakes it |

"Static" carries a lot of weight. Collision, lighting and navigation can all be baked in the editor, with no streaming and no runtime regeneration.

## Architecture overview

```
SagaTerrainData (asset)
  heightmap ─────┬──> chunk meshes (per LOD) ──> MeshRenderers ──> Saga/Terrain shader
                 ├──> normal map texture ───────────────────────────┘
                 ├──> MeshColliders (LOD0)
                 └──> query API (height / normal at x,z) ──> scatter, roads, placement tools
  splatmaps ─────────> Saga/Terrain shader
  layer list ────────> texture arrays ──> Saga/Terrain shader
```

All the data lives in one asset. A scene component (`SagaTerrain`) reads that asset and builds the meshes, colliders and material bindings. Brushes edit the asset, and the component rebuilds only what a stroke touched.

## 1. Height data

### Storage

The height is stored as a **heightmap**: a square grid of heights, one per vertex position. It uses 16 bits per sample (unsigned integer, 0–65535) mapped onto a min/max height range in metres.

- **Resolution: 2049 × 2049** for 1000 m, giving **0.49 m between samples**. The `+1` is so the grid has a sample on both edges: 2048 *cells* need 2049 *corners*. Unity Terrain uses the same convention, so imported heightmaps from tools that target it will fit.
- **Precision:** with a 200 m height range, one 16-bit step is 200 / 65535 ≈ 3 mm. That's far below anything you'd see. 8-bit would give 0.8 m steps, which shows up as visible terracing on gentle slopes. That's why heightmaps are always 16-bit.
- **Memory:** 2049² × 2 bytes ≈ 8 MB. Fine.

Where it's stored: a `ushort[]` inside `SagaTerrainData`, or a separate `.r16` / `.raw` file next to it (headerless 16-bit, the same format Gaea and World Machine export). Serialising 8 MB of YAML array is slow, so a binary sidecar file or a `Texture2D` in `R16_UNorm` format is better. **Open question.**

### Import

- Formats: `.r16` / `.raw` (16-bit little-endian, square), and 16-bit PNG.
- If the source is a different resolution, resample to 2049².
- Import into a *layer* (below), not over the whole result, so re-importing an updated Gaea export doesn't wipe hand sculpting.

### Layered or destructive editing

**Destructive:** one heightmap. Brushes and imports write straight into it. It's simple, but re-importing the base erases every brush stroke made on top of it.

**Layered (recommended):** the final height is composed from a stack:

1. **Base:** the imported heightmap.
2. **Sculpt:** a signed offset in metres that brushes write into. It starts at 0 everywhere.
3. **Stamps / splines:** procedural edits computed from scene objects. Flatten a city block, carve a road bed (`SagaRoad`), raise a pier landing.

`final = stamps(base + sculpt)`. It's recomposed when any layer changes, only inside the changed rectangle. Smooth and Flatten brushes read the *final* height but write into *sculpt*.

This is the same idea as non-destructive generation in `LinePrefabSpawner` and in the Environment Tools wiki: keep the inputs, and recompute the output from them.

The cost is 3 arrays instead of 1 (~24 MB), plus a compose step. That's worth it for workflow alone.

## 2. Meshes and LOD

### Why LOD matters at this size

At full resolution the map is 2049² ≈ **4.2 M vertices / 8.4 M triangles**. Looking across the island from ground level, most of that is far away. A chunk 500 m off covers a few hundred pixels yet would carry 33 k triangles. Each triangle there is smaller than a pixel. That wastes vertex work, and it also costs pixel shading. The GPU shades in 2×2 pixel blocks (**quads**), so a triangle covering one pixel still pays for four. This is **quad overdraw**, and with a heavy splat shader it adds up quickly.

**LOD (level of detail):** draw distant chunks with coarser grids.

### Chunks

- **Chunk size: 64 m** → 16 × 16 = 256 chunks over the map. At LOD0 a chunk is 129 × 129 vertices (128 cells at 0.5 m), which fits a 16-bit index buffer (< 65 536 vertices).
- Each LOD halves the resolution: LOD0 = 0.5 m, LOD1 = 1 m, LOD2 = 2 m, LOD3 = 4 m, LOD4 = 8 m (17 × 17 vertices).
- Pick the LOD by distance from the camera to the chunk. A **screen-space error** metric is the better version: it estimates how many pixels of height error a coarser LOD would produce at this distance, and picks the coarsest one under a budget (e.g. 1–2 px). Unity Terrain's "Pixel Error" setting is this.
- 256 renderers with one material is cheap for the **SRP Batcher**, URP's system for drawing many objects with the same shader without re-uploading material data.

### Two problems LOD creates

**Cracks.** Where a LOD0 chunk borders a LOD1 chunk, the fine edge has a vertex at every 0.5 m and the coarse edge every 1 m. The in-between fine vertices can sit at a height the coarse edge doesn't pass through, which opens a gap you can see sky through. Fixes, from simplest to best:

- **Skirts:** a strip of triangles hanging straight down from every chunk edge, a few metres deep. It doesn't close the crack, it hides it behind a wall of terrain-coloured triangles. Cheap and robust. **Start here.**
- **Stitching:** extra edge variants per chunk whose border triangles fan to match the neighbour's resolution. Exact, but you need up to 16 index buffers per LOD (one per combination of neighbour states).
- **Morphing (CDLOD):** see below.

**Popping.** When a chunk switches LOD, its silhouette jumps: hills shift slightly and highlights move. From first person on a slow walk across the map, that's noticeable. The fix is **geomorphing**: as a chunk approaches its switch distance, the vertex shader slides each fine vertex toward where the coarse grid would put it. At the switch point the two meshes are identical, so the change is invisible. Strugar's CDLOD is built around this. It needs each vertex to know its "coarse" height, stored in a second vertex attribute or computed from the heightmap in the vertex shader. **Later phase.** Ship skirts first and judge the popping by eye.

### CPU meshes vs GPU displacement

| | CPU chunk meshes | GPU displacement |
|---|---|---|
| How | C# builds a `Mesh` per chunk per LOD | One flat grid mesh drawn many times (instancing); the vertex shader reads the heightmap texture |
| Collision, NavMesh, GI | Use the meshes as-is | Need separate meshes or data anyway |
| Brush preview | Rebuild touched chunk meshes per stroke (Burst/Jobs keeps this a few ms) | Upload the changed texture region, instant |
| Morphing | Possible (second attribute) | Natural |
| Memory | All LODs of all chunks resident: ~1.33× LOD0 | Tiny |
| Debuggability | Meshes are visible in the inspector and frame debugger | Harder |

**Recommendation: CPU chunk meshes.** The terrain is static, and colliders, NavMesh and lightmapping/probes all want real meshes. Building those meshes once and drawing them is the simplest path. GPU displacement is what you pick when terrain streams or changes at runtime, and yours doesn't. Generate with the `Mesh.MeshData` API from Burst jobs so a brush stroke rebuilds a few chunks in milliseconds.

### Normals

If each LOD's mesh normals come from its own triangles, lighting changes shape when the LOD switches, even when the silhouette barely moves. A coarse grid smooths away small ridges, so their shading disappears.

Fix: bake a **normal map texture** from the full-resolution heightmap (central differences, one normal per sample) and have the shader read it per pixel. Every LOD then lights identically, and distant chunks keep the shading detail of 0.5 m geometry. Unity Terrain does the same (`_TerrainNormalmapTexture`).

Tangents: terrain can't rotate, and its UVs run along world X and Z, so the shader builds the tangent frame from the normal and world X. No tangent attribute needed.

## 3. Collision

- One `MeshCollider` per chunk at **LOD0**, independent of what's rendered. Physics shouldn't change when the camera moves.
- 256 colliders × 16 k vertices. Cooking (PhysX preprocessing a mesh into its collision structure) is the slow part of a rebuild, so it runs only when a stroke ends, not during the drag.
- Alternative: PhysX has a dedicated **heightfield** collider (stores heights only, smaller and faster to query), but Unity only exposes it through `TerrainCollider`, which needs a `TerrainData`. A hidden `TerrainData` used only for collision is possible. Unverified, and it brings Unity Terrain back in through a side door. Not planned.

## 4. Surface

### Layers

A **layer** is one ground material: sand, grass, dirt, rock, asphalt-edge, etc. Unlike `TerrainLayer`, these are our own `ScriptableObject`s, so they carry any fields we want. Fields mirror `Saga/Standard`:

- Base map + base color, normal map + normal scale, ORM + roughness / metallic / occlusion strength
- Height (in ORM **alpha**) for height blending
- Tiling in metres per repeat
- Optional: hex tiling on/off, triplanar on steep slopes

Layer textures are packed into **texture arrays**: one GPU texture object holding many same-size slices, indexed by layer number in the shader. So the layer count isn't capped by sampler slots, and the shader samples `layerAlbedo[i]` with a uniform loop. Requirement: every layer's textures share a size and format. This is the same constraint the deleted `SagaTerrainLayerArrays` enforced.

### Weights: where each layer shows

**Splatmap:** a texture covering the whole terrain whose channels are per-layer weights. RGBA holds 4 layers, so 2 splatmaps give 8. Resolution: 1024² over 1000 m ≈ 1 m per texel. That's enough for blends, because height blending sharpens them.

Sampling all 8 layers at every pixel is 8 × 3 textures = 24 samples. Most pixels have 1–2 layers with non-zero weight, so the shader can skip zero-weight layers with a **dynamic branch**: an `if` the GPU evaluates per pixel. It's cheap when neighbouring pixels agree, which they mostly do on terrain.

If 8 layers isn't enough, the standard upgrade is an **index map**: per texel, store the *indices* of the top 2–4 layers and their weights, rather than a weight for every layer. Any number of layers, constant cost. Not phase 1.

### Rules

Weights come from two sources, composed like height:

1. **Rules:** functions of the terrain itself. Each rule produces a weight for one layer:
   - **Height band:** sand below 2 m above water, grass above
   - **Slope:** rock above 35°
   - **Curvature:** convex ridges (exposed, eroded) vs concave gullies (where dirt and debris collect)
   - **Distance to water / roads:** a wet sand strip, a dirt verge beside asphalt
2. **Paint:** hand-painted overrides on top.

Rules are evaluated in the editor and baked into the splatmap along with the paint. So the shader only ever reads the result, and rule cost is paid once.

### Blending

**Height blending:** at a transition, compare each layer's height texture (plus its weight) and let the higher one win over a short depth. Sand fills the cracks between rocks instead of crossfading into a muddy average. One comparison per layer, essentially free.

### Breaking up tiling

From first person, the ground near your feet is the most-seen surface in the game, and a tiled texture repeats every few metres.

- **Hex tiling** near the camera (`StandardHexTiling.hlsl` functions can be reused directly). 3× samples per layer, so it's a per-layer toggle.
- **Macro variation:** one large-scale texture across the whole terrain, multiplying albedo. It breaks repetition at mid and far distance. One sample.
- **Distance tiling:** far away, sample a second time at a larger scale and blend toward it, so the repeat stops being visible at 200 m+.
- **Triplanar on cliffs only:** top-down UVs stretch on steep faces. Use triplanar where the slope is steep and plain planar elsewhere, since it's 3× the samples.

### Shader

`Saga/Terrain`, a feature shader built on Standard's passes through Standard's hooks (`SAGA_MODIFY_SURFACE`, `SAGA_EXTRA_MATERIAL_PROPERTIES`). Nothing feature-specific goes into Standard. An earlier shader with this name drew Unity's built-in Terrain; it was deleted and this one took its name.

## 5. Tools

All of these are a Scene-view `EditorTool` with an Overlay panel for brush settings, the pattern noted in the Environment Tools wiki.

### Height brushes

| Brush | What it does |
|---|---|
| Raise / Lower | Adds ± height with a falloff curve |
| Smooth | Moves each sample toward the average of its neighbours (blur) |
| Flatten | Pulls toward a target height, picked with a modifier-click |
| Set height | Hard target, for building pads and platforms |
| Noise | Adds fBm detail inside the brush |
| Stamp | Applies a heightmap shape (a crater, a dune) |

Shared: radius, strength, **falloff curve** (how strength fades from centre to edge; a smoothstep curve avoids a visible rim at the edge). Pressure if a tablet is used.

### Paint brushes

Paint a layer's weight into the paint splatmap. Weights at each texel are renormalised to sum to 1.

### Edit loop

Mouse drag → modify sculpt layer in brush rectangle → recompose final height in rectangle → rebuild touched chunks' render meshes + normal map region → (on mouse up) recook touched colliders.

### Undo

Unity's `Undo.RecordObject` on an 8 MB array copies the whole array per stroke, which is slow and grows memory quickly. Instead, record only the brush rectangle's **before** values per stroke into a custom undo entry. Unity has `Undo.RegisterCompleteObjectUndo` and custom undo via a small `ScriptableObject` per stroke. Exact approach: **open question.**

## 6. Integration

| System | Needs from terrain |
|---|---|
| Water (`Saga/Water`) | Water level known to the terrain: a shoreline band for wet sand and foam; the seabed must sit below the water material's depth max |
| Roads (`SagaRoad`) | Road splines as stamps: flatten a bed under the road and blend the shoulders |
| City / buildings | Footprint stamps: flat pads at street level |
| Scatter (`SagaSplineScatter`, `PoissonDiscSpawner`) | A query API: `SampleHeight(x, z)`, `SampleNormal(x, z)`, `SampleLayerWeight(layer, x, z)`, so filters like "grass layer, slope < 20°" use the same data as the shader |
| GI | Probes / APV (Unity's grid of baked light probes) rather than lightmaps. A 1 km lightmap at useful texel density wastes atlas space. **Open question** |
| NavMesh | Bake from the chunk meshes. Works as-is |
| Horizon | The map sits in sea. Beyond 1000 m, the seabed and water must continue to the horizon so the edge doesn't show: a flat outer ring or extended skirt |

## 7. Phases

1. **Data and display.** `SagaTerrainData` asset, heightmap import, layered compose (base + sculpt), chunk meshes at LOD0 only, colliders, normal map, a one-layer shader. *Goal: import a Gaea heightmap and walk on it.*
2. **Sculpting.** Height brushes, live chunk rebuild, collider recook on stroke end, region undo.
3. **Layers.** Layer assets, texture arrays, 2 splatmaps, paint brush, height blending.
4. **LOD.** Distance/error-based LOD, skirts. Measure the triangle count before and after.
5. **Rules and detail.** Slope/height/curvature/water rules, hex tiling, macro variation, distance tiling, cliff triplanar.
6. **Integration.** Road and city stamps, scatter query API, shoreline, horizon ring, NavMesh, GI.
7. **Polish.** Geomorphing if popping bothers you; index map if 8 layers isn't enough.

## Decided

- Height range: **-50 m to 150 m** (fixed constants on `SagaTerrainData`), ~3 mm per 16-bit step.
- Heightmap storage: **raw `.bytes` sidecars** beside the data asset (`<Asset>_Base.bytes` as 16-bit, `<Asset>_Sculpt.bytes` as 32-bit float metres), loaded as `TextAsset`.
- Chunk meshes: **rebuilt on enable**, never saved.
- Heightmap resolution is **per data asset** (513 / 1025 / 2049 / 4097); changing it resamples the layer files. A **Smoothing** radius (m) on the data asset blurs the composed height without touching the layers.
- **Mesh stride** on `SagaTerrain` (1 / 2 / 4 / 8 samples per vertex); chunks stay 128 cells, so a larger stride means fewer, larger chunks.
- **Tiling variation per layer:** hex tiling (sharpness, feature bias) and macro variation (map, tiling, strength) are copied from each layer's Standard material. Under hex tiling the layer's height map drives the patch blend, and the same hex-blended height feeds the layer height blend. Toggles are uniform branches, not keywords.
- **Layer count** is the highest filled slot on `SagaTerrain` (1-4), written to the runtime material as `_LayerCount`; bands above it get no coverage. The terrain material's inspector finds terrains in the open scenes using it and only shows the boundaries in use.
- **POM:** per layer (on, depth in metres, remap, step counts) copied from each Standard material; only the distance fade lives on the terrain material. The single march per pixel uses the step counts of the POM layers present, averaged by their share. The march runs in world metres against the POM layers' heights averaged by band share and renormalised to the full 0-1 range (POM-off layers don't enter the field); the fade across a boundary comes from the depth alone, which is linear in the POM layers' share. Then every layer samples at the hit. Self-shadowing per layer (toggle, hardness) marches from the hit toward the main light through the same combined surface, and is weighted by the share of shadowing layers.
- **LOD (first pass):** 5 levels per chunk (128 → 8 cells), one child renderer each under a Unity `LODGroup`. Each level's geometric error is measured against the finest mesh at build time; the LODGroup thresholds are derived from it and a Pixel Error budget (at 1080p). Cracks hidden by skirts sized from the coarsest error of the chunk and its neighbours. Normals per level, no geomorphing yet. Collider on the finest level. Vertices carry position + normal only.
- Surface (first pass): **4 layers, each a `Saga/Standard` material** assigned on `SagaTerrain`, whose values are copied into a runtime copy of the `Saga/Terrain` material (which holds only the blend settings). Not texture arrays yet. Layers are height bands: layers 1-3 each have one Start Height, layer 0 fills below layer 1, so the bands partition the height axis with no gaps. Each of layers 1-3 owns its lower boundary and everything that shapes it (transition width, edge noise, noise scale, height blend strength and depth); boundaries are height-blended one at a time, bottom-up, so no setting reaches another boundary. Height maps resolve the transitions. Slope rules were tried and removed for simplicity. No splatmap yet. Brushes deferred in favour of this.

## Gaps

What's still missing as of 2026-11-16, leaving out brushes and painting tools. Roughly in the order you'll notice them.

### Visible soon

1. **Cliffs stretch.** Textures project straight down, so on steep faces one texel smears over metres of rock. Slope rules were removed in favour of height bands, so nothing puts rock on cliffs either. Fix: triplanar projection above a slope threshold only (3× samples there), possibly with a "cliff layer" that overrides the bands by slope.
2. **LOD popping.** No geomorphing. On a slow first-person walk, distant ridges and their shading jump when a chunk changes level.
3. **Load cost in builds.** Chunks are built on enable, on the main thread, without Burst. In a build every scene load composes the heightmap, builds 1,280 meshes and cooks 256 colliders before the first frame. Fix: Burst/Jobs generation, or bake meshes and colliders into assets for builds.
4. **No baked lighting or static optimisations.** Chunks are runtime `DontSave` objects, so they can't be static: no lightmaps, no static batching, no baked occlusion culling. They're lit by probes/APV only, which was the plan, but it should be a decision. Whether URP's Surface Cache GI handles the LODGroups sensibly is unverified.
5. ~~**GI sees a flat sandy grey.**~~ Done: `TerrainMetaPass.hlsl` renders the whole terrain's albedo into uv space (chunk uv0 is 0-1 across the terrain, a downsampled height texture and `_TerrainBounds` locate the bands), using each layer's average colour from its smallest mip. No height blending in it.

### Gameplay hooks (first person)

6. ~~**No world-space queries.**~~ Done in `SagaTerrain.Queries.cs`: `FindAt`, `Contains`, `SampleHeight` / `SampleNormal` / `SampleSlope` (on the collider's triangles), `SampleLayerWeights` / `SampleDominantLayer` / `SampleDominantLayerMaterial` (band mix before height blending; the noise and coverage math is a C# twin of the shader's). Original note: `SagaTerrainData.SampleHeight` exists but only in the data's local space. `SagaTerrain` has no world-space `SampleHeight` / `SampleNormal`, and nothing answers "which layer is at this point?" That's needed for footstep sounds, effects and scatter rules, and means running the band, noise and height-blend logic in C#. Height-map values need either a CPU-readable copy or a band-weights-only approximation.
7. **No holes.** No way to cut caves or tunnel entrances. A hole layer, or dropping triangles under a mask.

### World integration

8. **No road or city stamps.** The stamp layer from section 1 isn't built, so `SagaRoad` splines sit on the terrain instead of shaping it.
9. **No shoreline.** No wet-sand darkening or foam where the terrain meets `Saga/Water`. The terrain doesn't know the water level.
10. **No horizon.** Past 1000 m the terrain ends, so from a hilltop you see its edge, with no seabed carrying on under the ocean.

### Smaller rendering gaps

11. **Depth/normals pass sees the flat surface.** SSAO and other screen-space effects get geometric normals, without normal-map or POM detail. Standard has the same limit.
12. ~~**No POM self-shadowing.**~~ Done.
13. **One sampler for every layer texture.** All 20 share Layer 0's base-map sampler, so filtering and anisotropy follow that one texture's import settings.
14. **No detail maps or emission per layer.** Probably fine for ground.
15. **Decals unverified.** Whether URP decals render onto `Saga/Standard`, and so onto the terrain, has never been checked (same open question as in the Environment Tools wiki).

### Memory (fine for now)

All five LOD levels stay resident, as do the composed `float[]` heights (16 MB at 2049²) and the layer TextAssets. Fine at 1 km; it only matters with several terrains or at 4097².

### Suggested order

1 (cliffs), then 6 (queries, which unblock footsteps and scatter), then 3 (build-time cost) before any build that matters. Geomorphing and the Meta pass can wait until the terrain looks right.

## Open questions

- Splatmap resolution and max layer count.
- Ground texel density near the camera: how many texture pixels per metre the closest ground gets. First person at 1.7 m eye height sees ground ~1 m away, so 512–1024 px/m is the usual range. This decides texture sizes for every layer.
- Undo implementation for large array edits.
- Lightmaps vs probes/APV for the terrain.

## Reading

**Complete systems**
- Mattias Widmark, *Terrain in Battlefield 3: A Modern, Complete and Scalable System*, GDC 2012. The best single overview.
- *Terrain Rendering in Far Cry 5*, GDC 2018. A modern GPU-driven version.
- *Procedural World Generation of Far Cry 5*, GDC 2018. The authoring/tools side.

**Rules and placement**
- Jaap van Muijden, *GPU-Based Procedural Placement in Horizon Zero Dawn*, GDC 2017. Density from terrain signals, which matches the rules section here.
- *Procedural World Generation of Ghost Recon Wildlands*, GDC 2017. Roads and settlements carved into terrain.

**LOD**
- Filip Strugar, *Continuous Distance-Dependent Level of Detail for Rendering Heightmaps* (CDLOD), 2009. Geomorphing, with source.
- Losasso & Hoppe, *Geometry Clipmaps*, SIGGRAPH 2004; GPU version in *GPU Gems 2*, ch. 2.

**Shading**
- Andrey Mishkinis, *Advanced Terrain Texture Splatting*, Gamasutra 2013. Height blending.
- Mikkelsen, *Practical Real-Time Hex-Tiling*, JCGT 2022 (already used in Standard).

**Height**
- Inigo Quilez, iquilezles.org: fBm, domain warping, noise derivatives.
- Sebastian Lague, *Coding Adventure: Hydraulic Erosion* (YouTube).

Speaker names for the Far Cry 5 and Wildlands talks are left off on purpose; check them when looking the talks up.
