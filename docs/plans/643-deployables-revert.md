# 643: telescopic ladders and drills have a launch choice in the editor; revert shows the craft as launched

## Problem (owner, 2026-10-24)

A craft with a retractable ladder could not start with it out, and after a revert to the SPH the ladder was out in the editor with no way to put it back.

## Diagnosis

A revert reopens the craft text recorded at launch (`RevertRecord.CraftText`), so no flight state (deployed ladder, gear, panels, legs) is carried back: that part of the request already held. The editor, though, offered an extend / retract choice only for wheels, legs, panels, antennas, radiators and generic animations. A ladder or a drill had none, so the editor drew the model's rest pose (the ladder out) and offered no row, and the craft file never saved the ladder's state.

## Change

- `PartWindowModel.IsEditorLadderOrDrill` joins `IsEditorDeployable`: a ladder and a surface drill get the "Extended / Retracted at launch" row, drawn by the existing deploy preview (default retracted, as the flight launches them).
- `EditorAssemblyDraftCraftWriter` writes `RetractableLadder` `StateName` and `ModuleAnimationGroup` `isDeployed` when a choice is made; `EditorAssemblyDraftCraftLoader` reads them back; `CraftDeployStates.ForLaunch` already launched the craft that way.

## Tests

`LadderLaunchState643Tests`: row and toggle, craft round trip, launch state as saved.
