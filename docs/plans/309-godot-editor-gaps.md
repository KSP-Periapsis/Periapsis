# 309-godot-editor-gaps.md — Godot editor: autosave craft, Clear, CoM and CoT markers

**Status:** DONE (2026-10-16). The Unity-side repointing (C# 9 offline compile only) was not run in the Editor. Closes parity-audit gaps 3 and 6 and duplicated rules 5 and 8. **Branch:** `309-godot-editor-gaps`

## Goal

The Godot vessel editor writes `autosave-<facility>.craft` on Launch and on Return and restores it on entry, has a Clear button that asks before it empties the draft, and can show the centre of mass and the centre of thrust as markers. Each rule that both heads need is in `sim/` first.

## Problem

- Unity's `EditorSaveLoadUI.AutosaveCraftPath` and `EditorLaunchUI.CopyToAutosave` owned the autosave name, place and write; Godot's Return wrote nothing, so a craft built and left was lost.
- The Godot editor had `Clear()` but no control for it; the draft's centre of mass (plan 303) and the thrust centre were drawn nowhere.
- Unity's `PartVesselRenderer.GetMaxThrust` carried its own parse of `maxThrust`; flight's thrust-weighted anchor (`DemoFreePlaySession.ThrustApplicationPoint`) was private.

## Solution

- **`sim/Craft/EditorCraftFiles`**: `AutosaveFileName`, `AutosavePath(editorDirectory, facility)`, `WriteAutosave`, `CopyLaunchToAutosave` (the launch file mirrored, as Unity does), `LoadAutosave`. Unity's `AutosaveCraftPath` is repointed to `AutosavePath`.
- **`sim/Craft/EditorCentres.Compute(draft, catalogue)`**: the draft snapshot's centre of mass (plan 303) and `CraftAssembly.ThrustCentre`, the thrust-weighted mean of engine part origins. `DemoFreePlaySession.ThrustApplicationPoint` now calls `ThrustCentre` (the body-frame map is linear: same value). `DemoEngineModule.BuildMaxThrustByPartName` is the flight thrust table, now built in one place; Unity's `GetMaxThrust` calls `TryReadStockEngineThrust`.
- **Godot editor**: `VesselEditor.WriteAutosave` / `RestoreAutosave` / `Return`; Launch copies the launch file to the autosave; `Boot.OpenEditor` restores when it builds an editor (only an empty draft is replaced); `Boot.ForgetEditors` drops the cached editors so the next entry is a fresh one. The tool strip gets **Clear** (a `ConfirmDialog` modal: Clear / Cancel / Escape) and **CoM/CoT** (off by default, as in Unity). `EditorScene` draws a yellow and a cyan unshaded sphere (0.2 m, over everything) at the assembly points through `EditorFrames`; `VesselEditor.RefreshCentres` moves them on every draft change, load, clear, fuel setting and interior origin change.

## Outcome

Harness numbers are in the task doc's report. Tests: `EditorGaps309Tests` (4).

## Open

- Unity's flight CoT marker sits at the thrust-vector transform of each engine; the shared rule uses part origins (the sim's own thrust anchor), so the Godot editor marker can sit a little off the nozzle. Not changed: flight physics apply thrust from the same part origins.
- Unity's editor also autosaves every 30 s; the Godot editor writes on Launch and Return only (the plan's scope).
- Clear does not delete the autosave: as in Unity, an empty draft writes none, so the previous autosave comes back on the next entry.
