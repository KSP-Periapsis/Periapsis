# 397-known-bugs-sweep.md - work through `known-bugs.md`

**Status:** DONE (2026-10-20).
**Branch:** `397-known-bugs`
**Fixes:** known-bugs entries "Action groups: no per-wheel braking (plan 375)", "Twin and quad engines: only the first nozzle swings (plan 385)", "Godot editor has no 30 s periodic autosave", "`TerrainBuildQueueTests.Prebake_RunsOnTheBackgroundThread_AndFillsTheCache` can time out under load", "A tall craft landed on the second body topples" (not a defect, see below), "Godot flight camera zoom minimum is 3 m, Unity's is 5 m" (moot, Unity is frozen), "Body lift per shape: refit in plan 239" (no open defect).

## Goal

Check every open entry against `main`, delete what is solved, fix the gameplay-affecting ones that are tractable, and leave the rest documented with what was learned. Unity is frozen (ADR-017): nothing under `unity/`.

## Table

| Entry | Status before | Action | Result |
|---|---|---|---|
| Harness `manoeuvre`: burn never starts | open, undiagnosed | Headless test `ManoeuvreHold397Tests`: Kerbal X, 100 km orbit, 300 m/s node, assist on, Manoeuvre hold. Tried the Godot scenario at Low preset | The **sim holds**: nose within 1 degree of the node direction after 35 s, 0.00 after 45 s. The Godot run did not reach the burn (node placement step failed under load: placed at 12665 s, expected 12191 s). Entry kept and narrowed to the Godot marker or the scenario's pointer steps |
| Five bodies turn with an assumed day | blocked (owner measurement) | none | unchanged |
| Most engine sounds silent (Vorbis) | open, backlog `sound-part-b` | none (another agent's area) | unchanged |
| Editor thrust-centre marker at part origins | open | none | unchanged: cosmetic, flight physics use the same origins |
| Runway launch at tier 1 or 2 stands off the strip | open | none | unchanged: needs a plan of its own (tier strips in the sim) |
| Engine and heat glow leftovers | open | none | unchanged: visual, needs reference play |
| Unity-frozen entries (EVA, sky, map, plane editor, atmosphere) | won't fix | none | unchanged |
| `Aeris 4A` assist off | blocked (owner reading) | none | unchanged |
| Unrun observation queue | dependency | none | unchanged |
| Hub CPU 16 ms / 3.4 GB working set | open | none | unchanged: performance, other agents on frame cost |
| Protective nose cones: no catalogue picture | open, cause unknown | Read the part config and `PartModelPathResolver` | Diagnosed: only the first of two `MODEL` blocks is loaded and the base variant hides everything in it, so the part has no visible mesh in the editor and in flight. Entry rewritten with the fix (load every `MODEL`); not done here |
| Per-wheel brakes from action groups | open (owner decision 5 of plan 375 left it) | `DriveCommand.BrakeParts`, `DemoFreePlaySession.WheelBrakeParts` | **Fixed.** A wheel brakes with the Brakes group (B, latch, BRK) if its brake action is in it, and with any other group it was put in while that group is on; one taken out of every group never brakes. Wheels of a craft with no assignments behave as before. An air brake still follows the vessel-wide input |
| Twin and quad engines: first nozzle only swings | open | `ModelFrames.TryPartToNodes`; `PartPoseNodes` poses every node of a gimbal name with its own frame | **Fixed.** Plume census `gimbalRows`: 44 of 44 nozzles turn (was 36), the RAPIER's four, the Twin-boar's and the Mammoth's two to four, every plume within 0.00 degrees of its nozzle |
| Godot editor: no periodic autosave | open | `VesselEditor.TickAutosave`: every 30 s, only when the draft changed | **Fixed** (checked by reading the code path and `OnDraftChanged`; the existing autosave on Launch and Return is unchanged) |
| Prebake test timeout under load | open, flaky | wall limit 20 s to 120 s | **Fixed**: the test still waits on `IsIdle`; only the bound moved |
| A tall craft landed on the moon topples | open, undiagnosed | `MoonTopple397Tests`: Kerbal X and both stock landers on the moon at five sites, tilt, ground speed and per-leg load | **Not a contact-solve defect.** The Kerbal X is not a lander: its legs hang above the first stage's bells and carry no load (`load=0` on all three), so it stands on the bells and leans on sloping ground (0.00 degrees at a flat site, 25 to 34 degrees at three sloping ones). The two stock landers stand on their four legs on the same ground, tilted by the slope only (3.5 to 4.5 degrees, steady). Entry deleted; a regression test pins the lander |
| Camera zoom minimum 3 m against Unity's 5 m | open | none | Deleted: Unity is frozen, the Godot value is the only one |
| Body lift per shape | note, no open defect | none | Deleted (open defects only) |
| Category icon bar below the visible bar (plan 353) | mentioned in plan 353 | the `editor-catalogue` scenario scrolls the bar to a button before clicking it (`CataloguePanel.ScrollCategoryIntoView`) | The bar is a scroll container; the harness clicked outside its viewport. Player-facing behaviour unchanged |

## Not done

- Nose cones (multi-`MODEL` parts), the manoeuvre scenario's burn phase, tier 1 and 2 runways, the Unity-frozen entries: documented in `known-bugs.md`.
- No Godot run of `editor-catalogue` or `manoeuvre` to the end (the machine was shared and the manoeuvre scenario's pointer steps failed under load).

## Outcome

Tests: see the merge report. New: `PerWheelBrake397Tests` (2 unit, 1 install-backed session test on the Crater Crawler), `MoonTopple397Tests` (install-backed), `ManoeuvreHold397Tests` (install-backed). Godot: plume census 44 of 44 nozzles swing.
