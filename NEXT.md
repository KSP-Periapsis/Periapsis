# NEXT.md — Texture Loading (U4 Gap)

## Goal

Load and apply textures from the reference install so parts display with their actual appearance instead of gray materials.

## Current State

- `ModelExtract.TextureRefs` contains texture filenames referenced by the model
- `TextureResolver.Resolve()` handles extension substitution (.dds, .png, .tga, .mbm) since .mu files often have incorrect extensions
- `TextureCache` exists for PNG save/load
- `PartLoader` currently creates a gray `Standard` shader material
- Parts display as cyan/gray cubes — unrecognizable

## Scope

### In scope
- Resolve texture paths from model directory using `TextureResolver`
- Load PNG and TGA textures as `Texture2D`
- Apply main texture (`_MainTex`) to part materials
- Cache loaded textures as PNG for faster subsequent loads
- Fallback to gray material when texture unavailable
- Texture statistics in `SettingsUI` (count, size)

### Out of scope (gaps)
- DDS texture loading (Unity can't load DDS at runtime without plugins)
- Normal maps, specular maps, emissive (only `_MainTex` for now)
- Shader graph / custom shader matching KSP's PBR materials
- Texture atlas merging or compression

## Architecture

### Texture loading flow
```
PartLoader.LoadPart()
  ├── Extract model directory (parent of .mu file)
  ├── Call model.ResolveTextures(modelDirectory) → List<TextureResolveResult>
  ├── For each resolved texture:
  │     ├── Check TextureCache (by source path hash)
  │     ├── On hit: load PNG from cache
  │     ├── On miss: load from install (PNG/TGA only, skip DDS)
  │     │     └── Save to TextureCache as PNG
  │     └── Store in Dictionary<int, Texture2D> (index → texture)
  ├── For each material in model:
  │     ├── Get MainTexIndex → texture index
  │     ├── Look up texture from dictionary
  │     ├── Create Material(Shader.Find("Standard"))
  │     ├── Set mainTexture = texture
  │     └── Store in List<Material>
  └── Assign materials to MeshRenderer (one per submesh, or shared)
```

### Cache integration
- Cache key: `SHA256(sourceTexturePath + "|" + modTime)` (same pattern as meshes)
- Cache location: `Application.persistentDataPath/PeriapsisCache/textures/{hash}.png`
- `CacheManager` already has `IsTextureCached()`, `RegisterTexture()`, `GetTextureCachePath()`
- `TextureCache.SaveTexture()` / `LoadTexture()` already implemented

### Material assignment
- Model has `Materials` list and `Meshes` list
- Each mesh has submeshes; each submesh corresponds to a material
- For simplicity: assign one material per mesh (using first material's main texture)
- Future: proper per-submesh material assignment

## Tasks

### Task A: Texture loading utility
Create `unity/Assets/Periapsis/Scripts/TextureLoader.cs`:
- `LoadTexture(string path)` → `Texture2D?`
  - Handles PNG and TGA via `ImageConversion.LoadImage()`
  - Returns null for DDS (logged as warning)
  - Sets `texture.name` to filename for debugging
- `LoadTextures(ModelExtract model, string modelDirectory, CacheManager cacheManager)` → `Dictionary<int, Texture2D>`
  - Calls `model.ResolveTextures(modelDirectory)`
  - For each resolved texture:
    - Check cache via `cacheManager.IsTextureCached()`
    - On hit: `TextureCache.LoadTexture()`
    - On miss: `LoadTexture()`, then `TextureCache.SaveTexture()` + `cacheManager.RegisterTexture()`
  - Skips DDS files with warning
  - Returns index → Texture2D map

### Task B: Material creation utility
Create `unity/Assets/Periapsis/Scripts/MaterialBuilder.cs`:
- `BuildMaterials(ModelExtract model, Dictionary<int, Texture2D> textures)` → `Material[]`
  - For each material in `model.Materials`:
    - Create `new Material(Shader.Find("Standard"))`
    - Get `material.MainTexIndex` → look up texture
    - If texture found: `mat.mainTexture = texture`
    - Else: `mat.color = Color.magenta` (pink fallback for missing textures)
    - Set `mat.name` for debugging
  - Returns array of materials

### Task C: Integrate with PartLoader
Modify `unity/Assets/Periapsis/Scripts/PartLoader.cs`:
- After mesh conversion, extract model directory: `Path.GetDirectoryName(modelPath)`
- Call `TextureLoader.LoadTextures(model, modelDirectory, CacheManager)`
- Call `MaterialBuilder.BuildMaterials(model, textures)`
- Assign materials to `meshRenderer.materials` (array, not single)
- Handle case where no textures loaded (fallback to pink material)
- Add logging: texture count, cache hits/misses

### Task D: Update SettingsUI
Modify `unity/Assets/Periapsis/Scripts/SettingsUI.cs`:
- `UpdateCacheStats()` already shows mesh count
- Add texture count: `stats.TextureCount`
- Format: "Cache: {meshCount} meshes, {textureCount} textures ({totalMB:F1} MB)"

### Task E: Documentation
Update `unity/README.md`:
- Add "Texture loading" section under U4
- Document supported formats (PNG, TGA) and gap (DDS)
- Note texture cache location and invalidation

Update `STATUS.md`:
- Mark texture loading complete
- Update test counts (if new tests added)

## Acceptance Criteria

```powershell
# All existing tests pass
dotnet test Periapsis.sln

# Plugins sync works
powershell -File unity/sync-plugins.ps1

# Headless still works
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
```

Manual testing (requires Unity Editor + reference install):
1. Load a part with textures → verify textures display (not gray)
2. Load same part again → verify texture cache hit (no re-load from install)
3. Load a part with DDS textures → verify graceful fallback to pink
4. Check SettingsUI → verify texture count in cache statistics
5. Change install path → verify texture cache cleared along with mesh cache

## Commit Policy

Commit + push once at the end (all tasks done, acceptance green).

## Notes

- DDS is the most common format in KSP installs — this is a significant gap
- Future: DDS loader plugin or pre-convert DDS→PNG during caching
- Texture memory can be large — consider mipmaps and compression later
- Some parts may have no textures (pure color materials) — handle gracefully
- Texture resolution paths may fail if install is incomplete — fallback to pink
