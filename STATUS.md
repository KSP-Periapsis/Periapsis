# STATUS.md — U3 Path Picker Complete

**Date:** 2026-08-10  
**Brief:** NEXT.md (U3 first-run path UI)  
**Status:** ✅ All tasks done, acceptance green

---

## Summary

U3 implements the first-run path picker UI and in-game settings menu for configuring a reference install. Users can browse for a game install folder, validate it (checks for `GameData/`), save the path, or continue in demo-only mode. Settings persist to `%AppData%/Periapsis/content-root.json`.

**Key deliverables:**
- `FolderPicker.cs` — Windows `System.Windows.Forms.FolderBrowserDialog` wrapper (platform gap documented)
- `PathPickerUI.cs` — First-run scene with browse/validate/save/skip controls
- `SettingsUI.cs` — In-game pause menu (ESC) with same path controls
- `ContentRootService.cs` — MonoBehaviour bridge to engine-agnostic content root service

**Tests:** 376 passing (106 data + 265 sim + 5 presentation)  
**Build:** net8.0 + netstandard2.1 both green  
**Headless:** `--demo-only` mode still works

---

## Files Changed

### Unity Scripts (new)
- `unity/Assets/Periapsis/Scripts/FolderPicker.cs`
- `unity/Assets/Periapsis/Scripts/PathPickerUI.cs`
- `unity/Assets/Periapsis/Scripts/SettingsUI.cs`
- `unity/Assets/Periapsis/Scripts/ContentRootService.cs`

### Docs Updated
- `unity/README.md` — added "Path picker (U3)" section
- `README.md` — updated unity/ description to mention U3
- `UNITY.md` — marked U3 done, added checklist
- `STATUS.md` — this report

---

## Architecture Notes

**Engine-agnostic reuse:** U3 wires Unity UI to the existing `data/Content/` service layer (U1). No sim/data changes required.

**Platform limitation:** `FolderPicker` uses `System.Windows.Forms` (Windows-only). Other platforms return null with a warning. Future: native plugin or third-party package.

**Settings persistence:** Uses `ContentRootSettingsStore` from U1. Path stored in `%AppData%/Periapsis/content-root.json`. Demo-only fallback always available.

**Scene flow:** `PathPicker` scene → validate/save → `FreePlay` scene. `SettingsUI` accessible from `FreePlay` via ESC key.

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

**U4 — Stock Part Loader** (pending)

Load a real part from the reference install's `GameData/` folder. Read `.mu` model files, instantiate Unity mesh, apply textures. Requires:
- Part config parser (already exists in `data/`)
- `.mu` loader (already exists in `data/`)
- Unity mesh/texture instantiation (new)
- Part registry in Unity (new)

See `NEXT.md` for U4 brief (to be written).

---

## Commit Policy

Per NEXT.md: commit + push once at the end (all tasks done, acceptance green).  
**Ready to commit.**
