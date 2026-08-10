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

## Scene setup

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

## ADR-002 boundary

- `sim/` and `data/` contain **zero** `UnityEngine` types.
- Unity scripts live under `unity/Assets/Periapsis/Scripts/` and may reference
  `UnityEngine` + the Periapsis DLLs.
- `dotnet test Periapsis.sln` does not require the Unity Editor.

## Scope

**Demo free-play + path picker (U3) + stock part loader (U4).** No texture loading yet (U5 or later).
See `NEXT.md` for the roadmap.

## Stock part loader (U4)

Load real parts from a reference install's GameData folder.

| Component | Role |
|---|---|
| `PartLoader` | Static utility: finds part config, loads .mu model, creates GameObject |
| `PartInstance` | Wrapper holding ConfigFile, ModelExtract, and GameObject |
| `MeshConverter` | Converts ModelExtract → Unity Mesh (positions, normals, UVs, submeshes) |
| `PartRegistry` | MonoBehaviour: caches loaded parts, handles load/unload |
| `PartDemoBootstrap` | Demo script: loads a test part on Start, positions camera |

**Usage:**
1. Configure a reference install via PathPicker (U3)
2. Add `PartRegistry` + `PartDemoBootstrap` to a scene
3. Set `partName` on `PartDemoBootstrap` (e.g., "probe-stack-point")
4. Play the scene

**Notes:**
- Textures not yet loaded — parts display with gray material
- Parts are cached in `PartRegistry` for reuse
- Call `PartRegistry.UnloadAll()` on scene cleanup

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
