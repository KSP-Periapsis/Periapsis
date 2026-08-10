# STATUS.md — U4 Stock Part Loader Complete

**Date:** 2026-08-10  
**Brief:** NEXT.md (U4 stock part loader)  
**Status:** ✅ All tasks done, acceptance green

---

## Summary

U4 implements loading real parts from a reference install's GameData folder. Parts are loaded via existing `data/` parsers (PartCatalogue, MuMeshExtractor), converted to Unity meshes, and displayed as GameObjects. A PartRegistry caches loaded parts for reuse.

**Key deliverables:**
- `PartLoader.cs` — Static utility: finds part config, loads .mu model, creates GameObject
- `PartInstance.cs` — Wrapper holding ConfigFile, ModelExtract, GameObject
- `MeshConverter.cs` — Converts ModelExtract → Unity Mesh (positions, normals, UVs, submeshes)
- `PartRegistry.cs` — MonoBehaviour: caches loaded parts, handles load/unload
- `PartDemoBootstrap.cs` — Demo script: loads a test part on Start, positions camera

**Tests:** 376 passing (106 data + 265 sim + 5 presentation)  
**Build:** net8.0 + netstandard2.1 both green  
**Headless:** `--demo-only` mode still works

---

## Files Changed

### Unity Scripts (new)
- `unity/Assets/Periapsis/Scripts/PartLoader.cs`
- `unity/Assets/Periapsis/Scripts/PartInstance.cs`
- `unity/Assets/Periapsis/Scripts/MeshConverter.cs`
- `unity/Assets/Periapsis/Scripts/PartRegistry.cs`
- `unity/Assets/Periapsis/Scripts/PartDemoBootstrap.cs`

### Docs Updated
- `unity/README.md` — added "Stock part loader (U4)" section
- `UNITY.md` — marked U4 done, added checklist
- `STATUS.md` — this report

---

## Architecture Notes

**Engine-agnostic reuse:** U4 uses existing `data/` loaders (MuMeshExtractor, PartCatalogue, ConfigParser). No sim/data changes required.

**Mesh conversion:** ModelExtract contains MeshData with positions (float[]), normals, UVs, and submeshes. MeshConverter combines all meshes into a single Unity Mesh with multiple submeshes.

**Part lookup:** PartLoader searches GameData recursively for .cfg files containing a PART node with matching name. Extracts the "model" key to locate the .mu file.

**Caching:** PartRegistry caches loaded PartInstances by name. Call UnloadPart() or UnloadAll() to cleanup.

**Texture gap:** Textures are not yet loaded (U5 or later). Parts display with gray Standard material.

---

## Acceptance Checks

```powershell
# Tests
dotnet test Periapsis.sln
# Result: 376 passed

# Plugins sync
powershell -File unity/sync-plugins.ps1
# Result: netstandard2.1 DLLs copied to unity/Assets/Periapsis/Plugins/

# Headless demo-only
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
# Result: 2 steps completed, no errors
```

All green. ✅

---

## Next Steps

**U5 — Derived Cache** (pending)

Cache imported meshes/textures under Application.persistentDataPath. Invalidate on path change. Never commit cache.

Or move to other priorities:
- Texture loading for parts
- Full part database scan
- Part editing / persistence
- Physics / collision for parts

See `NEXT.md` for next brief (to be written).

---

## Commit Policy

Per NEXT.md: commit + push once at the end (all tasks done, acceptance green).  
**Ready to commit.**
