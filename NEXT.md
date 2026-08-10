# NEXT.md — U5 Derived Cache

## Goal

Implement a derived cache system for imported meshes and textures. The cache stores processed assets under `Application.persistentDataPath` to avoid re-parsing `.mu` files and re-importing textures on every load.

## Scope

### In scope
- Cache directory structure under `Application.persistentDataPath/PeriapsisCache/`
- Cache key generation (hash of source file path + modification time)
- Mesh cache: serialize Unity Mesh to binary format
- Texture cache: save imported textures as PNG files
- Cache invalidation on install path change
- Cache clear button in SettingsUI
- Cache statistics display (count, size)

### Out of scope
- Texture loading from install (still U4 gap)
- Full part database pre-caching
- Cache compression
- Cross-platform cache sharing

## Architecture

### Cache location
```
Application.persistentDataPath/PeriapsisCache/
  ├── meshes/
  │   └── {hash}.mesh.bin
  ├── textures/
  │   └── {hash}.png
  └── cache.manifest.json
```

### Cache key
```
hash = SHA256(sourceFilePath + "|" + fileModificationTime)
```

### Cache manifest
```json
{
  "version": 1,
  "installPath": "C:/Games/KSP",
  "entries": [
    {
      "key": "abc123...",
      "sourcePath": "GameData/Squad/Parts/...",
      "sourceModTime": "2024-01-15T10:30:00Z",
      "cachePath": "meshes/abc123.mesh.bin",
      "type": "mesh"
    }
  ]
}
```

### Invalidation
- When install path changes, delete entire cache directory
- When clear button pressed, delete entire cache directory
- On load, verify source file still exists and mod time matches

## Tasks

### Task A: CacheManager (engine-agnostic)
Create `data/Cache/CacheManager.cs`:
- `GetCachePath()` → returns `Application.persistentDataPath/PeriapsisCache/`
- `GetMeshCachePath(hash)` → returns full path for mesh cache file
- `GetTextureCachePath(hash)` → returns full path for texture cache file
- `GenerateCacheKey(sourcePath)` → returns SHA256 hash
- `ClearCache()` → deletes entire cache directory
- `GetCacheStatistics()` → returns entry count and total size

**Note:** This lives in `data/` but uses `Application.persistentDataPath` via an injected path provider interface to maintain engine-agnostic design.

### Task B: MeshCache (Unity-side)
Create `unity/Assets/Periapsis/Scripts/MeshCache.cs`:
- `SaveMesh(hash, mesh)` → serializes Unity Mesh to binary
- `LoadMesh(hash)` → deserializes binary to Unity Mesh
- Uses Unity's Mesh serialization (vertices, normals, UVs, triangles)

### Task C: TextureCache (Unity-side)
Create `unity/Assets/Periapsis/Scripts/TextureCache.cs`:
- `SaveTexture(hash, texture)` → saves Texture2D as PNG
- `LoadTexture(hash)` → loads PNG to Texture2D
- Note: Texture loading from install still not implemented (future work)

### Task D: Integrate with PartLoader
Modify `unity/Assets/Periapsis/Scripts/PartLoader.cs`:
- Check mesh cache before parsing `.mu`
- Save to mesh cache after parsing
- Add cache hit/miss logging

### Task E: Cache UI
Modify `unity/Assets/Periapsis/Scripts/SettingsUI.cs`:
- Add "Clear Cache" button
- Add cache statistics display (entry count, total size in MB)
- Wire up to CacheManager.ClearCache()

### Task F: Cache invalidation
Modify `unity/Assets/Periapsis/Scripts/ContentRootService.cs`:
- When install path changes, call CacheManager.ClearCache()
- Update cache manifest with new install path

### Task G: Documentation
Update `unity/README.md`:
- Add "Derived Cache (U5)" section
- Document cache location, invalidation, clear button
- Note cache size is typically 10-50 MB per install

Update `STATUS.md`:
- Mark U5 complete
- Update test counts

## Acceptance Criteria

```powershell
# All existing tests pass
dotnet test Periapsis.sln

# Plugins sync works
powershell -File unity/sync-plugins.ps1

# Headless still works
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
```

Manual testing (requires Unity Editor):
1. Load a part → verify mesh cache file created
2. Load same part again → verify cache hit (no re-parse)
3. Change install path → verify cache cleared
4. Click "Clear Cache" button → verify cache directory deleted
5. Verify cache statistics display correctly

## Commit Policy

Commit + push once at the end (all tasks done, acceptance green).

## Notes

- This is the final U-series task
- After U5, we can move to texture loading, physics, or other features
- Cache is optional — system works without it (just slower)
- Cache is platform-specific (different persistentDataPath per OS)
