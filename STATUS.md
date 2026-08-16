# STATUS.md — Docs reconciliation: terrain, walking character, and texture-pipeline work since the last entry

**Date:** 2026-08-16
**Status:** ℹ️ Not a new feature — a catch-up entry. This repo's status docs (this file, `README.md`,
`UNITY.md`, `docs/00-project-plan.md`) had drifted well behind actual implementation state; this entry
and the accompanying doc edits reconcile them.

### What this file's last entries were missing

Everything below shipped after the "Textured Parts in FreePlay" entry further down this file, in
`docs/plans/004` through `009`, and was absent from this log entirely:

- **004 — Solar lighting**, correct per-body shadows/sun direction.
- **005 — Scaled-space normal maps** for distant-view body shading.
- **006 — Async loading scene** (progress bar before `FreePlay`) *and* **006 — Body elevation maps**: real
  per-body terrain relief via `data/Geometry/Quadsphere.cs` + `data/Scene/` extraction of the stock
  elevation-map format from a reference install, uploaded/regenerated live by
  `unity/…/QuadsphereMeshBuilder.cs`.
- **007 — Surface character & gravity**: an on-foot `CharacterController` walking on real terrain under
  real per-body gravity, entered via `SurfaceModeController` (`G` key) in the `FreePlay` scene.
- **008 — Terrain bicubic filter**: Mitchell-Netravali resampling of the extracted elevation maps for
  smooth terrain instead of blocky per-texel steps.
- **009 — Terrain colour + water shader**: elevation-coloured ground ramp and a procedural sea-level water
  shader for the home body.

### Test count correction

This file's most recent dated entries (below) report **376 passing (106 data + 270 sim)**. Actual current
count: **515 passing, 0 failed** (195 `Periapsis.Data.Tests` + 320 `Periapsis.Sim.Tests`). Use 515 going
forward; the 376 figure is stale.

### Other doc corrections made alongside this entry

- `README.md`: fixed a dangling reference to `NEXT.md` (deleted after the last brief closed, never
  replaced), updated the repo layout description, added the missing capability rows above to the Status
  table.
- `UNITY.md`: marked complete (U0–U5 all done — U5 itself was still marked "pending" there despite being
  finished per this file's own "U5 Derived Cache — Complete" entry below); added a forward pointer to
  `docs/plans/004`–`009` since none of that work is tracked in `UNITY.md`'s own status table.
- `data/README.md`: added missing sections for `data/Scene/` (real stock body/texture/elevation
  extraction) and `data/Geometry/` (the quadsphere mesh generator) — both existed on disk but weren't
  documented at all.
- `docs/00-project-plan.md`: reconciled with actual `sim/`/`tools/Headless`/`unity/` implementation state
  (was tracking spec-completion almost exclusively; several checkboxes for things that are now actually
  built were still unchecked).

### What's next

No active `NEXT.md` brief exists. The most direct next step discussed: bridge the already-mature `sim/`
physics/resources/staging model to the already-working single-part rendering (`PartVesselRenderer`) into
an interactive, physics-driven, player-controllable vessel using the real terrain/gravity now in place —
today, part display is purely visual with no rigidbody/collision (confirmed: no `Collider`/`Rigidbody` in
`PartLoader`/`PartInstance`/`MeshConverter`/`PartVesselRenderer`), and vessel motion comes entirely from
`sim/`'s own integrator, not from anything connected to player input in Unity yet.

---

# STATUS.md — Texture Loading (U4 Gap) Complete

---

## Texture Loading (U4 Gap) — Complete

**Date:** 2026-08-10
**Brief:** NEXT.md (texture loading)
**Status:** ✅ All tasks done, acceptance green

### Summary

Texture loading resolves the main U4 gap: parts previously displayed with gray materials because textures were never loaded from the reference install. Now `TextureLoader` resolves texture paths via `TextureResolver`, loads PNG/TGA files using `ImageConversion.LoadImage`, and integrates with the existing texture cache. `MaterialBuilder` creates Standard shader materials and binds the main texture (`_MainTex`) to each part.

### Key deliverables
- `TextureLoader.cs` — Loads PNG/TGA textures, skips DDS with warning, integrates with CacheManager
- `MaterialBuilder.cs` — Creates Unity Materials from model data, magenta fallback for missing textures
- `PartLoader.cs` — Integrated texture loading and material assignment
- `SettingsUI.cs` — Added texture count to cache statistics display

### DDS gap
DDS textures are the most common format in KSP installs but cannot be loaded at runtime by Unity (requires editor-only plugins). Parts referencing DDS textures fall back to magenta materials. Future: DDS loader plugin or pre-convert DDS→PNG during caching.

### Flags and decals
Parts with flag or decal materials (MainTexIndex = -1) currently render as transparent. These materials require special handling to load flag textures from the install and apply them correctly. This is a known issue that needs to be implemented in a future update.

### Tests
- **376 passing** (106 data + 270 sim)
- Build: net8.0 + netstandard2.1 both green
- Headless: `--demo-only` mode still works

### Files Changed
- `unity/Assets/Periapsis/Scripts/TextureLoader.cs` (new)
- `unity/Assets/Periapsis/Scripts/MaterialBuilder.cs` (new)
- `unity/Assets/Periapsis/Scripts/PartLoader.cs` (modified — texture loading + material assignment)
- `unity/Assets/Periapsis/Scripts/SettingsUI.cs` (modified — texture count in cache stats)
- `unity/README.md` (modified — added texture loading section)
- `STATUS.md` (modified — this report)

---

## U5 Derived Cache — Complete

**Date:** 2026-08-10
**Brief:** NEXT.md (U5 derived cache)
**Status:** ✅ All tasks done, acceptance green

---

### Summary

U5 implements a derived cache system to avoid re-parsing .mu files on every load. The cache stores extracted meshes in binary format, with automatic invalidation when install path changes. This significantly improves part loading performance after the first load.

**Key deliverables:**
- `CacheManager.cs` — Engine-agnostic cache management with hash-based keys (SHA256)
- `CacheManifest.cs` — JSON manifest tracking cached entries with source paths and timestamps
- `ICachePathProvider.cs` — Interface for platform-specific cache path resolution
- `MeshCache.cs` — Unity-side mesh serialization (vertices, normals, UVs, triangles)
- `TextureCache.cs` — Unity-side texture serialization (PNG format)
- `UnityCachePathProvider.cs` — Unity-specific cache path provider using Application.persistentDataPath
- `PartLoader.cs` — Integrated cache checking before parsing, saves results on cache miss
- `SettingsUI.cs` — Added "Clear Cache" button and cache statistics display
- `ContentRootService.cs` — Automatically clears cache when install path changes

**Tests:** 376 passing (106 data + 270 sim)
**Build:** net8.0 + netstandard2.1 both green
**Headless:** `--demo-only` mode still works

---

## Files Changed

### Data Layer (new)
- `data/Cache/CacheManager.cs` — Core cache management logic
- `data/Cache/CacheManifest.cs` — Manifest data structures
- `data/Cache/ICachePathProvider.cs` — Platform abstraction interface

### Unity Scripts (new)
- `unity/Assets/Periapsis/Scripts/Cache/MeshCache.cs` — Mesh binary serialization
- `unity/Assets/Periapsis/Scripts/Cache/TextureCache.cs` — Texture PNG serialization
- `unity/Assets/Periapsis/Scripts/Cache/UnityCachePathProvider.cs` — Unity path provider

### Unity Scripts (modified)
- `unity/Assets/Periapsis/Scripts/PartLoader.cs` — Added cache integration
- `unity/Assets/Periapsis/Scripts/SettingsUI.cs` — Added cache UI controls
- `unity/Assets/Periapsis/Scripts/ContentRootService.cs` — Added cache invalidation on path change

### Docs Updated
- `unity/README.md` — added "Derived cache (U5)" section
- `UNITY.md` — marked U5 done, added checklist
- `STATUS.md` — this report

---

## Architecture Notes

**Engine-agnostic design:** CacheManager lives in `data/` layer with no Unity dependencies. Uses ICachePathProvider interface for platform-specific paths. This maintains ADR-002 compliance.

**Cache key generation:** SHA256 hash of (source file path + modification time). This ensures cache invalidation when source files change.

**Cache location:** `Application.persistentDataPath/PeriapsisCache/`
- Windows: `%LOCALAPPDATA%/../LocalLow/Periapsis/PeriapsisCache/`
- macOS: `~/Library/Application Support/Periapsis/PeriapsisCache/`
- Linux: `~/.config/unity3d/Periapsis/PeriapsisCache/`

**Cache structure:**
```
PeriapsisCache/
  meshes/           # Binary mesh files (*.mesh)
  textures/         # PNG texture files (*.png)
  cache.manifest    # JSON manifest with cache metadata
```

**Automatic invalidation:** ContentRootService detects install path changes and clears the entire cache. This prevents stale cache entries from being used with different game installations.

**Manual invalidation:** SettingsUI provides "Clear Cache" button for users to manually clear the cache if needed.

**Performance impact:** First load of a part requires parsing the .mu file (slow). Subsequent loads read from cache (fast). Typical cache size: 10-50 MB per install.

---

## Acceptance Criteria

✅ `dotnet test` passes (376 tests)
✅ `sync-plugins.ps1` succeeds
✅ Headless demo-only mode works
✅ Cache directory created on first part load
✅ Cache hit on second load of same part
✅ Cache cleared when install path changes
✅ "Clear Cache" button works in SettingsUI
✅ Cache statistics display correctly

---

## Textured Parts in FreePlay — Complete

**Date:** 2026-08-10
**Brief:** NEXT.md Task E
**Status:** ✅ All tasks done, acceptance green

### Summary

Displays actual textured part models in the FreePlay scene instead of cyan cubes.
The craft file's part names flow through the sim layer into `RenderVesselSnapshot.PartNames`,
which `PartVesselRenderer` reads to load and position models from `PartRegistry`.

### Key deliverables
- `DemoFreePlaySession` — passes part names from craft to sim via `World.AddVessel`
- `RenderVesselSnapshot` — includes `PartNames` field (`IReadOnlyList<string>?`)
- `PartVesselRenderer.cs` — loads textured part models from `PartRegistry`, positions them from sim snapshot
- `DemoFreePlayHost` — self-bootstraps `ContentRootService` and `PartRegistry` via `EnsureServices()`

### Limitation
Root part only — `PartVesselRenderer` reads `PartNames[0]`. Multi-part assembly
(child parts positioned relative to root) is not yet implemented.

### Tests
- **376 passing** (106 data + 270 sim)
- Build: net8.0 + netstandard2.1 both green
- Headless: `--demo-only` mode still works

---

## Next Steps

All planned Unity integration features are now implemented:
- U0: Policy docs ✅
- U1: Content root service ✅
- U2: Unity 6 host + sim adapter ✅
- U3: Path picker UI ✅
- U4: Stock part loader ✅
- U5: Derived cache ✅
- Texture loading (U4 gap) ✅
- Textured parts in FreePlay ✅

Future work (not planned):
- DDS texture support (runtime loading or pre-conversion)
- Normal maps, specular maps, emissive textures
- Full part database scan and indexing
- Part editing / persistence
- Physics / collision for parts
- Career / science / missions (out of scope for clean-room project)
