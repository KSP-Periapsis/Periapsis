# 1947: a close-up camera for a sim vessel, the dropped KIS wrench pictured, the digest exceptions of plan 1943

**Status:** partly done. Done: the harness close-up option (`-shot-vessel`, `-shot-distance`) and the close-up taken with the sun high. Not done: a picture that shows a recognisable wrench on the pad deck. The camera is verified (above the deck, looking down); the wrench is not visible in the picture and the cause is not found. The digest exceptions of plan 1943 run 2 did not reproduce (see Findings). Branch `1947-kis-drop-closeup` (from `origin/experimental-native-modssupport`), committed, not pushed.

## Problem

Plans 1942 and 1943 could not photograph the dropped `KIS_wrench`: the close-up camera looked up at the pad grate from below. Plan 1943 also logged 3 exceptions in the digest after the drop in its run 2 (0 in run 1).

## Change

- `godot/Scripts/Harness/Common/ShotCloseUp.cs` (new): the close-up pose. The camera stands `distance` metres from the target at 40 degrees above the horizon, on the +X/+Z diagonal, up = Godot up. `Distance` reads `-shot-distance` (a value that is not a positive number gives the default 3 m). `FindVessel` maps `last-dropped` (the vessel holding the dropped part) or a sim vessel's rails name to a vessel index.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, the `-mods-kis-drop` close-up: `-shot-vessel <name|last-dropped>` (default `last-dropped`) picks the framed vessel; the picture is `closeup-<vessel>.png`. The close-up log lines now also give the sim's height above the drawn ground, every vessel's drawn root (Godot metres), and the camera's position and forward direction as the picture is taken.

The old close-up offset (1.6, 1.4, 1.6 m) is replaced by the pose above; the target stays the vessel root plus 0.05 m up.

## Runs

Harness: `editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-drop 0 -sun-elevation 70 -shot-vessel last-dropped -shot-distance 3`; `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS` both the 55 names of plan 1891 plus `KIS`; `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `PERIAPSIS_FAULT_SITES=1`, `--max-fps 30 --audio-driver Dummy`, install `<install>` (read only), fresh `-saves` and `-content-settings` per run, all output under `<runs>`.

| run | change | exceptions in total | close-up |
|---|---|---|---|
| 1 | first close-up option | 2 (both MechJeb) | dark, grate from below, no wrench |
| 2 | close-up diagnostics (drawn roots) | 0 | same look |
| 3 | camera diagnostics | 0 | same look |

Runs 2 and 3 measured, for the framed item (vessel 1): drawn root (1.473, 0.003, 0.924) Godot metres; the craft's drawn root (vessel 0) at (0, 0, 0); the sim's height of the item above the drawn ground 5.867 m; the pad deck 5.850 m above the drawn ground. The camera stood at (3.098, 1.981, 2.549) looking along (-0.542, -0.643, -0.542), so it is above the deck and looks down at the target (run 3). Pictures: `<runs>\run3\closeup-last-dropped.png`, copied to `<scratchpad>\p1947-wrench.png`.

## Findings

- **The camera is not the fault.** The target and the camera are where the new pose puts them, and the camera is above the deck looking down (run 3 log). The item is drawn at deck level (root y 0.003 against the craft's root at 0, the container stands on the grate in `p1937-drop.png`), so the drawn position agrees with the sim's rest on the deck.
- **The picture does not show a recognisable wrench.** `p1947-wrench.png` is dark: the grate's slats fill the frame and the centre is a black area. No wrench shape can be picked out. The cause is not found. Candidates not yet tested: the wrench's own mesh is not drawn (a stand-in gap in its model), the grate hides it (the deck is an open grate, so the item can sit in a hole), or the sun at 70 degrees does not light the top of the deck where the item lies. A test that would separate them: a close-up of the craft's container at the same pose (the container is drawn on the grate in `p1937-drop.png`), and a run that hides the probe's mesh.
- **The item's scale and rotation are not checked by the picture.** Nothing in the frame is identifiable, so the turn (plan 1943: 90 degrees about Y) is still not verified by eye.
- **Digest exceptions of plan 1943 run 2 (3 exceptions) did not reproduce.** Run 1 here logged 2, both `MechJebModuleCustomInfoWindow threw an exception in DrawGUI: NullReferenceException` (the MechJeb stage-stats window, `MuMech.MechJebModuleStageStats.RunSimulation`). Runs 2 and 3 logged 0. The exceptions are MechJeb's own window, not a KIS stand-in: none is a KIS or stand-in call, and the drop and pick-back report `exceptions 0`. No fix. Not chased further: they depend on whether MechJeb's window is open during the run.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (after the last change).
- Quick tier (`PERIAPSIS_KSP_INSTALL` set, `--filter "Tier!=Install&Tier!=Slow"`): ModHost 364 passed, 7 skipped; Data 1343 passed; Sim 6214 passed, 1 skipped; 0 failed. Three `Passed!` lines.
- `modhost` and `sim` are not changed by this plan, so their warning count is not rebuilt here.
- No unit test: `ShotCloseUp` uses Godot types, and the Godot head has no test project in the quick tier.
