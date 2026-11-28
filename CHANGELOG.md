# Changelog

## 0.2.4

- One sample, Demo. The Material Library sample is gone: the 17 materials and their textures the Demo's scenes use moved into it with their GUIDs, and the materials nothing used (about 520 MB) were deleted.
- Saga > Create Scene and the setup page's Create Saga Scene copy the Demo's Saga scene, importing the Demo sample first if it isn't in the project. The template GUID was stale and the template was never importable, so it failed everywhere before.

## 0.2.0 — 2026-11-26

Targets Unity 7 (7000.0) with URP 17.7, Input System 7, Localization 2.0.

### Drop-in
- Test scenes and media are authored in the SagaTestbed project and ship as two samples, Demo and Material Library, imported on demand from Package Manager. Saga > Development > Export Samples copies them into `Samples~`.
- Control glyphs are core package content (`UI/Glyphs`).
- Demo content no longer references a game's assets: Vice's bottle, frame and paper art, the LeartesStudios grass and metal textures, and a new checker image were copied in with new GUIDs; scenes use Saga's default controls.
- The Bistro scene and its importer left Saga entirely; they belong to the game using them.
- Configs load the project's `Resources/Saga/<name>` first and the package's `Resources/SagaDefaults/<name>` otherwise: AudioConfig, LoadingScreenSettings, ShaderWarmupSettings.
- Project Settings > Saga: setup checks with fixes (linear color, Input System, URP on every quality level, Localization settings, locale, SagaUI tables, strings, Always Included Shaders, Frame Timing Stats) and project copies of configs.
- GameObject > Saga > Game UI / Main Menu UI / Player prefabs. HUDs, the note reader and the pause menu find the player and save controller when their references are empty.
- Editor tools that generate content write under `Assets/Saga/`.
- Localization Settings are the project's, not the package's.
- Project Setup adds Saga's renderer features (screen-space GI, backdrop blur, underwater) to a project's own renderers.
- Cinemachine is a required dependency; `Saga.Rendering.Cinemachine` no longer compiles conditionally.
- Removed dead objects: Godray and GroundMask sub-assets in the renderers, HDRP material version sub-objects and a removed grass interactor in the Demo, the Demo's probe volume baking set reference.
- The Demo's grass uses Saga/Foliage; the HDRP Shader Graph is gone.
- README: Unity 7 requirement, package-only install, DLSS/FSR 2 modules, required input action names.

### Added
- Debug console, frame-time graph, `pso` and `caption` commands (development builds).
- Version label and log folder button; localization of every menu string through the SagaUI table.
- Captions and subtitles, rumble, shader warmup from traced `GraphicsStateCollection`s.
- Render scale and upscalers (Bilinear, FSR 1, STP, FSR 2, DLSS), selected through URP 17.7's `SetUpscaler`.
- Motion vectors for Foliage and Grass wind, and for grass parting around the camera.

### Changed
- `GameTime` owns the gameplay time scale; menus restore to it instead of a snapshot.

## 0.1.0

First version: the rendering stack, world features, gameplay, UI framework.
