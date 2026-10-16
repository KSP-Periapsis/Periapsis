# 303-editor-com-offset.md — The editor's centre of mass uses flight's mass point

**Status:** DONE (2026-10-16). **Fixes:** known-bugs "Editor snapshots place mass at part origins" (plan 297), removed.
**Branch:** `303-editor-com-offset`

## Problem

Plan 297 made flight place each part's mass at origin + `CoMOffset` (through the part pose). `EditorAssemblyDraft.Snapshot()` built its `CraftAssemblyPart`s without the offset, so the editor's centre of mass sat at part origins: 0.55 m (assembly Z, with fuel) from flight's on the stock `Aeris 4A`.

## Fix

One shared function, `CraftAssemblyPart.CoMOffsetOf(PartDefinition?)` (wraps `DragOcclusion.ReadCentreOfMassOffset`), is the only place a definition becomes the offset. `CraftAssembly.Build` (flight) and `EditorAssemblyDraft.Snapshot(partCatalogue)` (editor) both call it; both then use the existing `MassPoint` and `CraftAssembly.ComputeCom`. No second copy of the rule. `EditorStageAnalysis.Analyse` passes its catalogue to the snapshot. `Snapshot()` without a catalogue keeps the old behaviour (mass at origins) so callers that have no catalogue are unchanged.

## Which readouts change

- Snapshot `CentreOfMass`: changes (this is the fix).
- Stage dV: unchanged. It uses masses and Isp only; the CoM does not enter. TWR: unchanged (thrust over total weight, no lever arm).
- Mass readouts (dry/wet mass): unchanged, mass is the sum, not its position.
- Godot editor: shows no CoM marker and uses no snapshot CoM; its stage column goes through `Analyse` (unchanged numbers). Unity editor: `VesselEditorController.RebuildPreview` calls `Draft.Snapshot()` for part poses only, with `rebaseToCentreOfMass: false`; no CoM consumer, so no Unity change and no Unity compile needed. (The preview's "CoM marker" sits at the render origin, not the CoM; not touched here.)

## Tests (`EditorComOffset303Tests`, 3)

- Two-part draft, hand-summed: 1 t at the origin and 3 t at (0, 2, 0) turned 90 degrees about Y with `CoMOffset (0, 0, 0.8)`: mass point (0.8, 2, 0), CoM (0.6, 1.5, 0); at origins (0, 1.5, 0).
- Corpus, editor (draft loaded from the craft, `Snapshot(catalogue)`) against flight (`CraftAssembly.Build`), dry masses on both: `Aeris 4A` differs 0.000000 m (editor at origins: 1.1179 m off), Kerbal X 0.000000 m (at origins: 0.0028 m off). Bound 1 mm.
