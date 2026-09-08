# Periapsis — Unity 6 presentation host

## Unity version

**Unity 6.3 LTS (6000.3.21f1)** — recorded in `ProjectSettings/ProjectVersion.txt`.
Upgrades are deliberate (ADR-003).

## Opening the project

1. Run the plugin sync (see below).
2. Open `unity/` folder in Unity Hub → Unity 6.3 LTS.
3. Open the `FreePlay` scene (or create one with the scripts below).

## Sync plugins

The sim and data DLLs are built from source and copied into the Unity project
as precompiled plugins. No Unity Editor required for the build step.

```powershell
# From repo root
powershell -File unity/sync-plugins.ps1
```

```bash
# Linux / macOS
bash unity/sync-plugins.sh
```

Output: `unity/Assets/Periapsis/Plugins/Periapsis.Data.dll` + `Periapsis.Sim.dll`.

After any change under `sim/` or `data/`, re-run this before expecting the Editor to
see new types. Unity compiles against the copied DLLs, not the `.cs` next door.

## C# version (do not mix these up)

| Code | Language | Target |
|---|---|---|
| `sim/`, `data/` | `<LangVersion>latest</LangVersion>` | `net8.0` + **netstandard2.1** (the plugin Unity loads) |
| `unity/Assets/**/*.cs` | **C# 9 only** | Unity’s own compiler |

netstandard2.1 is the *API* the plugins expose. It does not force C# 9 on `sim/`.
It also does not lift Unity scripts to C# 10.

**Illegal in `unity/Assets/` (common footguns):** `with` on structs, file-scoped
namespaces, `global using`, raw string literals (`"""`), `required` members.
Use a constructor or a local copy instead of `with`. Scripts already use
block namespaces (`namespace Periapsis.UnityIntegration { }`) for this reason.

## Scenes are code-generated — do not hand-edit the `.unity` files

`PathPicker.unity`, `FreePlay.unity`, and `PartsViewer.unity` are all produced by
`Assets/Periapsis/Editor/SceneBuilder.cs` via the **Periapsis → Build Scenes** menu
command, not assembled by hand in the Editor.

**Never edit the scene YAML directly to change what's in one of these three scenes.**
The next `Build Scenes` run overwrites it silently, and even just opening a
stale copy in the Editor and hitting Save can write the old in-memory version
back over a manual edit — so a fix that looks applied on disk can vanish with
no error. This already cost a round-trip once: `PartsViewer` had `SimHost` /
`DemoFreePlayHost` / `PlaceholderRenderer` / `DebugOverlay` (the solar-system
orbit-stepping stack, copy-pasted from `BuildFreePlayScene()`) wired into
`BuildPartsViewerScene()` in `SceneBuilder.cs`, so a hand-edit to the `.unity`
file kept getting reintroduced.

To change one of these three scenes: edit the matching `Build*Scene()` method in
`SceneBuilder.cs`, then re-run **Periapsis → Build Scenes**.

`PartsViewer` in particular must stay simulation-free — a single static part
held at the origin via `PartRegistry` + `PartDemoBootstrap`. The orbit-stepping
components (`DemoFreePlayHost`, `PlaceholderRenderer`, `DebugOverlay`,
`BodyRenderer`, `OrbitLineRenderer`, `SolarSystemCamera`) belong only in
`BuildFreePlayScene()`.

## Scene setup

The table below is for building an additional custom scene by hand (e.g. in a
throwaway test scene) — it does not apply to the three generated scenes above.
Attach these MonoBehaviours to a GameObject (e.g. an empty "SimHost"):

| Component | Role |
|---|---|
| `DemoFreePlayHost` | Bootstrap: creates `DemoFreePlaySession`, steps sim each frame |
| `PlaceholderRenderer` | Reads `RenderFrameSnapshot`, draws spheres/cubes |
| `DebugOverlay` | Optional on-screen UT / body / vessel count |

Camera: attach `CameraFollow` to the Main Camera for orbit controls.

## Scale policy

Sim operates in metres (float64 world positions). Unity display is float32.

- **Vessels:** 1:1 metre-to-Unity-unit. Camera-local positions are small
  (origin follows primary vessel), so float32 precision is fine.
- **Bodies:** raw radii are huge (e.g. 600 km planet). Display applies
  `log10(1 + radius * displayScale) * 10` with a minimum floor. This keeps
  planets visible without filling the screen. Adjust
  `bodyRadiusDisplayScale` and `minBodyDisplayRadius` on `DemoFreePlayHost`.

## Physics timestep rule

**Always use `Time.deltaTime` to advance the simulation.** Never use fixed-step
loops that call `Session.Step(fixedDt)` once per frame — this makes the sim
frame-rate dependent (at 300fps you get 5× speed vs 60fps).

Correct:
```csharp
Session.Step(Time.deltaTime * timeScale);
```

Wrong:
```csharp
// BUG: ceil(deltaTime / simDt) is always ≥ 1, so every frame advances
// by a full simDt regardless of actual elapsed time.
var steps = Mathf.CeilToInt(Time.deltaTime / simDt);
for (var i = 0; i < steps; i++) Session.Step(simDt);
```

`Time.deltaTime` is already the real elapsed time since the last frame. Passing
it directly to `Session.Step` ensures 1 real second = 1 sim second (when
`timeScale = 1`), at any frame rate.

## ADR-002 boundary

- `sim/` and `data/` contain **zero** `UnityEngine` types.
- Unity scripts live under `unity/Assets/Periapsis/Scripts/` and may reference
  `UnityEngine` + the Periapsis DLLs.
- `dotnet test Periapsis.sln` does not require the Unity Editor.

## Scope

**Demo free-play + path picker (U3) + stock part loader (U4) + texture loading.**
Roadmap: `docs/00-project-plan.md` for the standing plan, `docs/plans/` for per-feature plans.

## Stock part loader (U4)

Load real parts from a reference install's GameData folder.

| Component | Role |
|---|---|
| `PartLoader` | Static utility: finds part config, loads .mu model, creates GameObject |
| `PartInstance` | Wrapper holding ConfigFile, ModelExtract, and GameObject |
| `MeshConverter` | Converts ModelExtract → Unity Mesh (positions, normals, UVs, submeshes) |
| `TextureLoader` | Loads PNG/TGA textures from install, integrates with texture cache |
| `MaterialBuilder` | Creates Unity Materials from model data + loaded textures |
| `PartRegistry` | MonoBehaviour: caches loaded parts, handles load/unload |
| `PartDemoBootstrap` | Demo script: loads a test part on Start, positions camera |

**Usage:**
1. Configure a reference install via PathPicker (U3)
2. Add `PartRegistry` + `PartDemoBootstrap` to a scene
3. Set `partName` on `PartDemoBootstrap` (e.g., "probe-stack-point")
4. Play the scene

**Notes:**
- Parts are cached in `PartRegistry` for reuse
- Call `PartRegistry.UnloadAll()` on scene cleanup

## Texture loading

Load textures from the reference install and apply them to part materials.

**Supported formats:** PNG, TGA (via `ImageConversion.LoadImage`).

**Gap:** DDS textures are not supported at runtime (Unity cannot load DDS without
editor-only plugins). Parts referencing DDS textures fall back to magenta materials.

| Component | Role |
|---|---|
| `TextureLoader` | Resolves texture paths, loads PNG/TGA files, integrates with texture cache |
| `MaterialBuilder` | Creates `Standard` shader materials, binds main textures, magenta fallback for missing |

**Texture cache:** stored alongside mesh cache in
`Application.persistentDataPath/PeriapsisCache/textures/`. Textures are saved as PNG
on first load; subsequent loads read from cache. Cache is invalidated when the
install path changes (same as mesh cache).

**Loading flow:**
1. `PartLoader` extracts model directory from .mu file path
2. `TextureLoader.LoadTextures()` resolves texture references via `TextureResolver`
3. Each texture checked against cache (by source path hash) — hit: load from cache, miss: load from install and save to cache
4. `MaterialBuilder.BuildMaterials()` creates one Material per model material, binding `_MainTex`
5. Materials assigned to `MeshRenderer.materials` on the part GameObject

**Notes:**
- Only `_MainTex` (albedo) is applied — normal maps, specular, emissive not yet supported
- DDS is the most common format in KSP installs — this is a significant gap
- Future: DDS loader plugin or pre-convert DDS→PNG during caching

## Textured parts in FreePlay

Displays actual textured part models instead of cyan cubes in the FreePlay scene.

**Data flow:** craft file → `DemoFreePlaySession` (extracts part names) → sim `World`
→ `RenderVesselSnapshot.PartNames` → `PartVesselRenderer` → `PartRegistry` (loads
textured model via `PartLoader`).

| Component | Role |
|---|---|
| `PartVesselRenderer` | Reads `RenderFrameSnapshot`, loads part models from `PartRegistry`, positions them |

**Scene setup:** `DemoFreePlayHost` now self-bootstraps `ContentRootService` and
`PartRegistry` (via `EnsureServices()` in `Start()`), so the FreePlay scene does
not need manual GameObject setup for textured-part loading.

**Multi-part vessels:** `PartVesselRenderer` draws every part from
`RenderVesselSnapshot.Parts` as children of a vessel-root GameObject. Part poses
are vessel-body-local (metres, +Z forward). `PartRegistry` caches inactive
templates and instantiates clones per slot. Unloadable types get a per-part
placeholder. The vessel-root handles Factor scale, landed attach, and icon display.

**Player craft path:** `DemoFreePlayHost` has an Inspector `craftPath` field
(relative to the install root). When set, FreePlay loads that `.craft` file and
uses `PartCatalogue.FromDirectory(GameData)` for the part catalogue. Empty path
→ demo craft (placeholders). `loadRealParts` defaults to true.

**Fallback:** cyan cube (via `PlaceholderRenderer`-style box) when the part is not
found in the registry or the registry is unavailable.

## Derived cache (U5)

Cache imported meshes to avoid re-parsing .mu files on every load.

| Component | Role |
|---|---|
| `CacheManager` | Engine-agnostic cache manager (in `data/Cache/`) |
| `MeshCache` | Unity-side mesh serialization (binary format) |
| `TextureCache` | Unity-side texture serialization (PNG format) |
| `UnityCachePathProvider` | Provides Unity-specific cache path (`Application.persistentDataPath/PeriapsisCache`) |

**Cache location:**
- Windows: `%LOCALAPPDATA%/../LocalLow/Periapsis/PeriapsisCache/`
- macOS: `~/Library/Application Support/Periapsis/PeriapsisCache/`
- Linux: `~/.config/unity3d/Periapsis/PeriapsisCache/`

**Cache structure:**
```
PeriapsisCache/
  meshes/           # Binary mesh files
  textures/         # PNG texture files
  cache.manifest    # JSON manifest with cache metadata
```

**Cache invalidation:**
- Automatically cleared when install path changes (via `ContentRootService`)
- Can be manually cleared via `CacheManager.ClearCache()` or SettingsUI "Clear Cache" button
- Cache statistics (mesh count, texture count, total size) shown in SettingsUI

**Integration:**
- `PartLoader` automatically checks cache before parsing .mu files
- Cache hits skip the expensive mesh extraction and conversion
- Cache misses parse the .mu file and save the result to cache

**Notes:**
- Cache is optional — system works without it (just slower)
- Cache is platform-specific (different paths per OS)
- Typical cache size: 10-50 MB per install

## Path picker (U3)

First-run flow: `PathPicker` scene → browse/validate/save → `FreePlay` scene.

| Component | Role |
|---|---|
| `ContentRootService` | Loads settings on Start, exposes roots to UI scripts |
| `PathPickerUI` | First-run scene: browse, validate, save, skip-to-demo-only |
| `SettingsUI` | In-game pause menu (ESC) with same path controls |
| `FolderPicker` | Windows `System.Windows.Forms.FolderBrowserDialog` wrapper |

**Platform note:** folder picker is Windows-only in U3. Other platforms return null
(documented gap — future: native plugin or third-party package).

Settings persist to `%AppData%/Periapsis/content-root.json` (see `data/Content/`).
