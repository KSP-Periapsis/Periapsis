# STATUS.md — U5 Derived Cache Complete

**Date:** 2026-08-10
**Brief:** NEXT.md (U5 derived cache)
**Status:** ✅ All tasks done, acceptance green

---

## Summary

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

**Tests:** 376 passing (106 data + 265 sim + 5 presentation)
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

## Next Steps

U5 completes the Unity integration track. All planned features are now implemented:
- U0: Policy docs ✅
- U1: Content root service ✅
- U2: Unity 6 host + sim adapter ✅
- U3: Path picker UI ✅
- U4: Stock part loader ✅
- U5: Derived cache ✅

Future work (not planned):
- Texture loading from install (parts currently use gray material)
- Full part database scan and indexing
- Part editing / persistence
- Physics / collision for parts
- Career / science / missions (out of scope for clean-room project)
