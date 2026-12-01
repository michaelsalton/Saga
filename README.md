# Saga

Saga is a game framework for Unity's Universal Render Pipeline (URP 17). Its core is a custom physically based rendering library that replaces URP's Lit shader with its own PBR shading model and adds renderer features on top. Around that sit world-building (terrain, roads, splines), gameplay (player, camera, interaction, saving), and a UI framework. Each area is its own assembly, and rendering depends on none of the others.

## Installing in a project

Requires Unity 7 (7000.0 or later) with URP 17.7. Saga uses URP 17.7's upscaler API, so it won't install on Unity 6. Package Manager pulls in its dependencies (URP, Input System, Localization, Cinemachine, Splines) on its own.

Install it as a package (git URL, embedded under `Packages/`, or a local `file:` path). Don't copy it into `Assets/`: its shaders include each other by `Packages/com.saltbox.saga/...` paths, which only resolve for a package.

1. Package Manager > + > Add package from git URL: `git@github.com:michaelsalton/Saga.git#v0.3.0` (SSH, so the machine needs a key with access to the repo). Pin a tag: an untagged URL follows whatever was pushed last.
2. **Saga > Project Setup** (Project Settings > Saga). Fix each item marked Needs fixing; Optional items are for development builds.
3. In a scene: **GameObject > Saga > Game UI** and **Player** for a level, **Main Menu UI** for the menu scene. References to the player and save controller fill themselves in at startup.
4. To change a config for this game (tips, mixer, warmup traces), use **Create project copy** on the setup page and edit the copy.
5. New scene: **Saga > Create Scene...** (or **Create Saga Scene** on the setup page) copies the Demo scene, hierarchy and all, to a path you pick. Its assets come from the **Demo** sample (scenes, props, example credits and notes, terrain, and the Saga/Standard materials and textures they use, about 1.7 GB), which it imports into `Assets/Samples/Saga/<version>/` the first time. The sample can also be imported by hand from Package Manager > Saga > **Samples**. The furnace test isn't a sample: Saga generates it into `Assets/Saga/Furnace`.

### DLSS and FSR 2

The Graphics settings page only offers upscalers that can run on the machine. DLSS and FSR 2 also need Unity's built-in vendor modules, which Saga doesn't depend on, so a project has to add them itself: `com.unity.modules.nvidia` and `com.unity.modules.amd` in `Packages/manifest.json` (version `1.0.0`). Without them, the list stops at STP.

### Using your own input actions

Saga's components each take an Input Action Asset, and the prefabs point at `Defaults/Input/SagaPlayerControls`. A game that swaps in its own asset has to keep these names, since Saga looks them up by name and throws if they're missing:

- Map `Player`: `Move`, `Look`, `Jump`, `Crouch`, `Sprint`, `Walk`, `Interact`, `Torch`, `Pause`, `GameMenu`
- Map `UI`: `CloseMenu`, `NextTab`, `PreviousTab`, `ScrollPage`

The key bindings page lists the actions in the `Player` map.

An installed package is read-only. Saga writes nothing into itself at runtime; editor tools that generate content (furnace test, captures) write under `Assets/Saga/`.

## Developing Saga

Saga is developed as an embedded package (a git submodule under a game's `Packages/`), so its files are writable. Test scenes and media live in the separate **SagaTestbed** project, which references this same folder by path (`file:../../Vice/Packages/com.saltbox.saga`). After changing the UI or player setup in the testbed's scenes, run **Saga > Development > Save Prefabs From Open Scene** there and check the Console for dependencies outside the package.

The samples are authored in the testbed under `Assets/Saga/Demo`; **Saga > Development > Export Samples** copies them, `.meta` files included, into `Samples~`, which Unity never imports. Don't import Saga's own samples back into the testbed: the copies would carry the same GUIDs as the originals. Content in the samples must not reference anything outside the samples and the package; copy it in with new GUIDs instead.

The Demo sample includes assets from the LeartesStudios "Miami Vice City" Asset Store pack (the grass prefab's mesh and textures, and the steel material's textures). Asset Store licenses generally allow use in your own projects but not redistribution, so keep the Saga repo private while they're in it.

## Layout

Code is grouped by feature: everything a feature owns (C#, shaders, editor code) sits in that feature's folder.

| Folder | Assembly | Contents |
|---|---|---|
| `Rendering/` | `Saga.Rendering` | The core stack: shared shader library, `Saga/Standard`, lighting, camera, post effects, debug views |
| `Rendering/ShaderLibrary/` | — | `.hlsl` includes shared by more than one feature |
| `Rendering/Standard/` | — | `Saga/Standard` and its shader GUI |
| `Rendering/Lighting/` | — | Time of day, sky, reflection probes, screen-space GI |
| `Rendering/Camera/` | — | Camera basis, pixel camera, display settings |
| `Rendering/Post/` | — | Quantize, outline, backdrop blur, colour-vision filter |
| `Rendering/Decals/` | — | `Saga/Decal`, the DBuffer projector shader for URP's Decal feature, and GameObject > Saga > Decal |
| `Rendering/Debug/` | — | Buffer debug view, furnace test |
| `Rendering/Warmup/` | — | Pipeline state precaching from traced `GraphicsStateCollection`s, compiled under the main menu and finished under the loading cover |
| `Rendering/Editor/` | `Saga.Rendering.Editor` | The editor assembly; each feature's `Editor/` folder joins it through an `.asmref` |
| `World/` | `Saga.World` | Features that live in the world: Water, Grass, Terrain, Foliage, Wind, roads, splines, decal scatter and rule-based decal placer |
| `World/Editor/` | `Saga.World.Editor` | The editor assembly; each feature's `Editor/` folder joins it through an `.asmref` |
| `Audio/` | `Saga.Audio` | Mixer buses and their volumes, pause, and music that crossfades across scene loads; references nothing else in Saga, so Gameplay and UI can both use it |
| `Gameplay/` | `Saga.Gameplay` | Player, camera, interaction, saving, settings |
| `UI/` | `Saga.UI`, `Saga.UI.Menus` | UI framework and menus |
| `Tools/DevTools/` | `Saga.DevTools` | In-game debug console (backtick) and frame-time graph. Compiles only under `UNITY_EDITOR`, `DEVELOPMENT_BUILD` or `SAGA_DEV_TOOLS`, so release builds don't contain it; nothing may reference it except code under the same constraint |
| `Tools/Editor/` | `Saga.Tools.Editor` | Hierarchy folders, toolbar, level-design tools, importers, Project Settings > Saga, the GameObject > Saga prefabs |
| `Settings/` | — | Render pipeline, renderer, and volume assets; Project Settings > Saga copies them into a project rather than using them in place |
| `Defaults/` | — | Fallback configs under `Resources/SagaDefaults` (audio, loading screen, shader warmup), the mixer, default controls, the UI click; a project's own copy under `Resources/Saga` wins |
| `Prefabs/` | — | Game UI, main menu UI and player, saved from the testbed's scenes |
| `UI/Glyphs/` | — | Control-prompt art (Kenney input prompts, CC0) and `SagaControlGlyphs`, which maps bindings to it |
| `Samples~/` | — | Demo, importable from Package Manager and imported by Saga > Create Scene; exported from the testbed |
| `Tests/Editor/` | `Saga.Tests.Editor` | EditMode tests; editor only, under `UNITY_INCLUDE_TESTS` |
| `Docs~/` | — | Notes and plans; the `~` keeps Unity from importing them |

`Saga.World` references `Saga.Rendering`; never the reverse. A world feature can use the core stack, but the core stack knows nothing about water or grass.

Inside a feature folder:

- Larger World features split into `Runtime/`, `Shaders/` and `Editor/`. Small features keep their C# and shaders side by side.
- An `Editor/` folder inside a feature needs an `.asmref` pointing at its area's editor assembly. Without one, an assembly definition claims its whole folder tree, so the editor code would compile into the runtime assembly and break player builds.
- An include goes in `Rendering/ShaderLibrary/` only once a second feature needs it; until then it stays in its feature's folder.

## Game systems

What a game gets from the prefabs and assets, and where each is set up:

- **Startup sequence**: logos, title and disclaimer cards before the main menu. Create > Saga > UI > Startup Sequence, then assign it to **Startup Sequence** on the main menu's `MainMenuController`. Cards can wait for a press, play a sound, or run once per install (Brightness and Subtitles setup cards).
- **Journal and Glossary**: the game menu's two tabs. Notes (Create > Saga > Note) are collected by `Readable` objects; glossary entries (Create > Saga > Glossary Entry) are unlocked by a note's **Glossary Entries**, a `GlossaryUnlock` trigger, or inspection. Category names are lists on `GameMenuController`; each note or entry picks one from a dropdown. Saves need `JournalSaveable` and `GlossarySaveable` with their catalogs (Find All ... In Project on each catalog).
- **Object inspection**: add `Inspectable` to an object with MeshRenderers. The player turns and zooms a copy of it; a note can be hidden on one side.
- **Photo mode**: on the pause menu unless `PauseController` turns it off. Captures go to `persistentDataPath/Photos`.
- **Accessibility**: subtitles and sound captions, colour filters, Reduce Flashing and Shake (read `GameSettings.Current.ReduceFlashing` in your own flashes and shakes), rebinding, UI scale.
- **Ambience**: `WindAmbience` and `WaterAmbience` take a loop each; Saga ships none.
- **Menu side**: `UIRoot`'s **Menu Side** puts every menu on that UI against the left or right edge.

## Validation and tests

**Saga > Validate Scene** lists problems in the open scenes that Unity doesn't flag until Play: the main menu and game UI mixed, savers without a player, cameras with post-processing off in front of volumes, probes nothing renders, missing catalogs and scripts. Saving a scene logs them to the Console (Saga > Validate Scene On Save toggles it). **Saga > Validate Materials** finds pink shaders, metal that renders as a black mirror, broken texture references, leftover properties and Git LFS pointer files. Both offer a fix where the answer is clear.

EditMode tests live in `Tests/Editor`. A project lists them in Window > General > Test Runner once its `Packages/manifest.json` has `"testables": ["com.saltbox.saga"]`.

## Standard shader

`Saga/Standard` is a metallic-roughness PBR shader. Direct lighting is Cook-Torrance: a GGX (Trowbridge-Reitz) normal distribution, height-correlated Smith masking-shadowing, and Schlick's Fresnel approximation, applied to the main light and every additional light. Indirect lighting combines baked GI or light probes for diffuse with URP's reflection probes for specular, weighted by an analytic environment BRDF fit, so the indirect term needs no lookup texture. The shared BRDF terms live in `Rendering/ShaderLibrary/PBR.hlsl`.

Materials take albedo, a normal map, and a packed ORM texture (R = ambient occlusion, G = roughness, B = metallic). The shader also supports world-space triplanar UVs, so architecture can be textured without hand-authored UVs; parallax occlusion mapping from a height map; and emissive maps that feed HDR bloom.
