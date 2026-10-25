# Distributable build (export)

**Goal (owner 2026-10-25):** produce a runnable build of the Godot head that a player can start without the editor.

**Diagnosis so far:**
- No `godot/export_presets.cfg` exists; nothing has been exported yet.
- The head needs the double-precision engine (`godot/build-engine.ps1`/`.sh`), so export templates must come from that
  build too; stock templates are single-precision and won't do.
- The install folder is already chosen in-game: `godot/Scripts/Boot/PathPicker.cs` (plan 272) shows a folder picker when
  no valid install is remembered and saves the choice. No `-install` parameter is needed in a build.

**Work:** export presets for Windows, macOS and Linux (ADR-015), building the double-precision export templates
(`.ps1` + `.sh`), a build script that exports with the version stamp of plan 641, and a check that the exported Windows
build starts and reaches the picker/menu. The build must contain no install content.
