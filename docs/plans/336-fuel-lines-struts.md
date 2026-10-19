# 336-fuel-lines-struts.md — Fuel lines and struts, placed in two clicks

**Status:** DONE (2026-10-17). Godot head and the shared `sim/` (Unity frozen, ADR-017). **Branch:** `336-fuel-lines-struts`

## Goal

The external fuel duct and the strut are placed as in the original game: the first click mounts the part's start on a part's surface, a line then follows the cursor, and the
second click on another part's surface sets the end. The line is blocked when it passes through a third part, symmetry copies work, the link is saved in the craft's own keys so stock
craft with fuel lines and struts load and round-trip, fuel flows from the first part to the second in the shared cross-feed (so editor and flight delta-v and staging account for it), and in
flight the line is drawn between its parts and gone when either part is.

## What already existed (plans 084, 237, 265)

- A fuel line's target is carried end to end (`PARTDATA tgt` to `CraftAssemblyPart.FuelLineTargetInstanceId`, the draft entry, the writer, `FlightSave`, docking) and `ActiveEngines.BuildFeedReach`
  makes the directed cross-feed (source = the line's parent, target = `tgt`), used by the flight burn, the stage walk, the flight stage stack and the editor analysis alike. Highest-stage tank drains first.
- `PARTDATA pos/rot/dir` (`LinkedMeshAttachment`) is carried the same way and the line is drawn from the part origin to `pos` in flight (`LinkedMeshNodes`, shared `LinkedMeshPose`).

## What was missing

1. No way to make a line in the Godot editor: a fuel line was placed as any surface part, with no end, no link and no target.
2. The Godot editor did not draw lines at all (plan 237 did it for the Unity editor only): a placed or loaded line showed in its rest pose.
3. A strut's `tgt` was read by nobody (only fuel lines kept it), so a strut had no second end in the data.
4. Nothing removed a line whose ends were cut apart: a decoupler firing between a line's mount and its target left the line drawn from the stage that stayed into empty space.

## Solution

**Data (`sim/`).** `CraftAssemblyPart.StrutTargetInstanceId` and `EditorAssemblyDraftEntry.StrutTargetEntryId` carry a strut's target the way the fuel line's is (`CraftAssembly.IsStrut`: `CModuleStrut` or the part name).
The loader reads `tgt` for either kind, the writer writes `tgt` and `pos/rot/dir` for either, `FlightSave` persists `strutTarget`, docking renames it. `LinkTargetInstanceId`/`LinkTargetEntryId` read whichever the part has. Only the fuel line's target feeds
`BuildFeedReach`, so the flow rule is unchanged.

**Rules (`sim/Craft/EditorCompoundLink.cs`, shared by the heads).**
- `BuildLink(partPose, end, endNormal)` makes `pos`, `dir`, `rot` (docs/01 section 12.6.5.2).
- `Evaluate(...)`: two different parts, 5 cm to the part's `maxLength` (10 m), and no third part on the segment (the line may cross the part it starts on, as in the original). `EntryAt` finds the part under a carried end with a probe from just outside it.
- `LinkLanded(...)`: after the ordinary surface commit (`EditorPlacement.Commit`, with its symmetry copies), the primary gets the clicked end and each copy gets that end carried by the rigid motion from the primary's stored pose to its own, on whichever part is there; a copy that cannot stand is taken off again and said in the warnings. Working from the stored poses means a copy that the surface rule skipped does not shift the others.
- `EditorPlacement.CommitSubtreeOnto`: a line that rode along in a picked-up branch keeps its link when the part it reaches came along (the pair moved as one body) and is dropped, with a warning, when that part stayed behind.
- `EditorAssemblyDraft.RemoveDanglingLinks`: a line whose target entry is gone is removed (the controller calls it after every change and a discard).

**World (`CompoundLinkRules`).** `DecouplerSplit` and `RemoveParts` drop, from each piece, every compound part whose target is not on that piece, and `RemoveParts` first extends the destroyed set to the lines that reach it. A strut across a decoupler is gone when the decoupler fires. The craft is one rigid body in the sim with no joint model, so there is no joint to stiffen: a strut's "rigid link" is satisfied already, and what it adds is the connectivity (it is not carried across a cut).

**Godot editor.**
- `EditorLinkedMesh`, `EditorScene.Rebuild`: every placed line is drawn from its mount to its end by the flight head's own `LinkedMeshNodes`, hidden when its target is gone.
- `EditorPlacementController.Compound.cs`: with a compound part in hand the first click fixes the start (the ordinary surface hover, symmetry copies included) and clears the ghost; from then on the cursor ray (against the placed parts, never against another line) picks the end, snapped like the start (meridian snap, squared normal), the shared rule answers, and a ghost line (and its twins) is drawn from each start to the end carried onto it (see-through, fainter when the line may not stand; the attach marker sits on the end). The status line says "Line to <part>: <metres>" or "Line blocked: <reason>". The second click places, or does nothing while the end is refused. Escape and a still right click cancel both clicks.

## Outcome

**Also found and fixed on the way: lines were drawn 25 % too long (plans 237 and 265).** `LinkedMeshNodes` laid `PARTDATA pos` in the model's local units, under the root scaled by `RescaleFactor` (1.25), so a drawn line ended 25 % past its link, inside the target tank. The editor's see-through ghost showed it (0.34 m on a 1.48 m duct), the flight `linked` scenario hid it because its hand value was `|pos| x ModelScale`, i.e. the same wrong number. `pos` is in metres in the part's own frame: the Kerbal X's six links end on the drawn target surface within 0.023 m and the Rover + Skycrane's ten within 0.010 m, measured in the editor. `LinkedMeshNodes.CloneLocal` converts; `linked` now expects `|pos|` (all six lines 0.00000 m off, lengths 0.729 / 0.980 / 0.973 m). Recorded in `docs/01` section 12.6.5.1.

Harness `editor-links` (new, `EditorCheck.Links.cs`, passes in 24 s): pod, tank, ring of two boosters on radial decouplers.
- Fuel line: first click on a booster fixes the start (nothing is placed, two ghost lines are drawn, the line and its twin), the line follows the cursor, the ghost's far end is on the cursor's end point (gap 0 m), the status reads "Line to fuelTank: 1.48 m"; the second click places the line and its twin, each mounted on a booster, `FuelLineTargetEntryId` = the core tank, link length 1.4807 m; the drawn end meets the link (0 m) and the link's end is on the core's surface (0 m). The same for a strut (1.4979 m, `StrutTargetEntryId`).
- A strut from one booster to the other crosses the core: "Line blocked: the line passes through another part (fuelTank)", the click places nothing, Escape cancels both clicks and every ghost.
- Save and load: 4 `PARTDATA` nodes written, 4 links read back with kind, target and ends (0 m); a strut mounted on the core that reaches a booster, with its ring copy (the copy's end is swept about the core and lands on the other booster); picking a booster off and cancelling restores it with its lines, dropping it on the catalogue removes every line that sat on it or reached it (6 lines to 0, 4 parts left, the scene draws exactly the draft).
- Stock craft in the editor: Ariane 5 (3 fuel lines, 4 struts), Kerbal X (6 fuel lines), Rover + Skycrane (4 fuel lines, 6 struts): every line drawn, gap 0 m, end on the target within 0.023 m (Ariane 5's three fuel lines are 5 to 10 m long and run parallel to the core: not measurable by the surface probe, drawn with gap 0 m). Kerbal X launched: its 6 fuel lines drawn in flight (gap 0 m); staging until the boosters are away (12 vessels): 0 lines aboard the 3-part core stack, none reaching a part that is gone, the drawing shows exactly the lines aboard.
- Screenshots: `editor-links-fuelline-1/2/placed.png`, `-strut-*`, `-blocked.png`, `-loaded.png`, `-pickedup.png`, `-stock-*.png`, `-flight.png`, `-flight-staged.png`.

Unit tests (`FuelLinesStruts336Tests`, 20): the link rule (two parts, length range, a third part blocks and the line's own part does not, the end probe, `BuildLink` geometry), `SweepEnd` and `SweepCentre`, `LinkLanded` with a ring and a refused copy, a strut and a fuel line through the craft file, the draft and the flight save, 107 stock struts (105 with a target that resolves, 2 never linked: `tgt = 0`; 87 of the 105 after editor load, write, parse, build, the other 18 are in files the editor cannot open for parts defined nowhere in the install), a decoupler cut and a destroyed target, dangling draft lines, a picked-up branch keeping or losing a line, and fuel flow and delta-v:
- Kerbal X (6 fuel lines): the engines' feed sets go from 4, 6, 6, 6, 6, 6, 6, 6 tanks to 4, 6, 6, 12, 12, 18, 18, 42 with the lines; the editor stack and the flight stack both read 5817.5 m/s (stage 7: 3264.1, stage 2: 2553.4), with and without the lines (every engine is lit in one stage, so the lines change who can burn what but not the stage's total).
- A craft whose side tank has no engine of its own (synthetic, parts of a stock fuel line): without the line the stack reads 915.86 m/s, with it 2175.59 m/s, editor and flight equal to 1e-3 m/s, both equal to the hand rocket equation (the engine burns the side tank through the line, then the decoupler drops it).

`dotnet test Periapsis.sln`: Data 1079 passed; Sim 3040 tests, all passed (one new test needed its ring grouped after `SweepCentre` was added; rerun on its own, 20 of 20). Harness after the rebase onto 334 and 335: `editor-links`, `editor`, `editor-nodes`, `editor-gizmo` (1600x900), `editor-staging`, `editor-plane` passed; `editor-symmetry` and `linked` passed before it.

Design notes. The strut's "rigid link": the sim has no joint model (a craft is one rigid body), so there is nothing to stiffen; what a strut adds is that it goes when a cut separates its ends. A line may run through the part it starts on (as in the original), not through a third. The symmetry copies' ends are swept about the part that is not in the ring (the core), because the surface rule's twins are not one rigid motion of the craft (the twin reflects the position and turns the orientation). The editor draws lines through the flight head's own `LinkedMeshNodes`.

## Open

- Moving a part with the gizmo does not move the far end of a line that reaches it (the end is stored in the line's own frame): the drawn line then no longer meets its target. Picking a part up and putting it down drops such lines (above); the gizmo is not changed here.
- (Solved by plan 365: the walk now splits at each decoupler drop and the drain follows the separation stage.) The stage walk burned a stage's whole feed set at once and drops decouplers only between stages, so an asparagus craft's extra delta-v from draining the outer boosters first is not modelled (plan 084 had the drain order for flight; the stack's per-stage total is the same with and without lines on the Kerbal X, whose engines are all lit in one stage).
