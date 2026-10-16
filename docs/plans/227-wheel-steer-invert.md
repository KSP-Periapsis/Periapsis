# 227-wheel-steer-invert.md — Per-wheel steering direction: Auto / Normal / Inverted / Off

**Status:** DONE (2026-10-14). Per-wheel steering mode Auto/Normal/Inverted/Off in editor and flight windows, saved in craft and flight saves; Auto resolves against the wheelbase midpoint; wheel steering sign corrected for every craft.
**Branch:** `227-wheel-steer-invert`
**Fixes:** owner report 2026-10-14 "the A4 plane crab-walks when turning: all wheels steer the same way".

## Goal

A plane or rover turns about a point instead of crabbing sideways. By default every steerable wheel behind the centre of
mass steers opposite to the command; the player can set each wheel to Auto, Normal or Inverted from its right-click
window, in the vessel editor and in flight, and the choice is saved with the craft and with flight saves.

## Problem

`ContactElement.SteerSign` (`sim/Physics/GroundContactDynamics.cs`) already flips steering, and is honoured by the
contact solver and the wheel visuals (`DemoFreePlaySession`, `_wheelStates`). `FromSpec` sets it to −1 only when the
part's `ModuleWheelSteering` carries `autoSteeringAdjust = true` and the wheel's foot is behind the CoM along the nose
axis (`Dot(anchor, forward) < 0`; anchor is CoM-relative, forward is body +Z = nose). Only 4 part modules in the
install carry the key (`census-keys-by-path.txt`), the rover wheels; plane gear lacks it, so the `Aeris 4A`'s main gear
steers with the nose gear and the plane crabs.

## Solution

1. **Model.** A per-part steering mode `Auto | Normal | Inverted` (sparse, absent = Auto).
   - Editor: a field on `PartLaunchSettings` (with `IsEmpty`, equality, hash), set through
     `EditorAssemblyDraft.SetLaunchSettings` (symmetry fan-out comes for free).
   - Flight: a sparse per-part dictionary on `WorldVessel` with a `World` setter, carried through every vessel copy /
     split / merge site exactly as `DeployStates` is.
2. **Rule.** Modes `Auto | Normal | Inverted | Off`. `Auto`: a wheel **ahead of the wheelbase midpoint** along the nose = +1;
   behind it = −1 when the part carries `autoSteeringAdjust` (the existing rule), else **0 — the wheel does not steer**
   (plane main gear). The reference is the midpoint of the feet (along the control-frame nose) of every wheel that is not a
   leg, steerable or not: (min+max)/2; if they all lie within 0.1 m (one axle) every wheel is ahead. Owner's design
   choice 2026-10-14, `[H]`: the midpoint is stable as fuel burns, where the CoM, only 0.18 m from the Aeris mains, flipped
   them. `Normal` = +1, `Inverted` = −1, `Off` = 0. A sign of 0 must leave the wheel's rolling direction straight in both the
   contact solver and the wheel visuals. Applied where the session builds contact elements (feet are the contact anchors;
   the editor uses part origins). Legs and wheels with zero steering range get no setting and no menu entry.
3. **Persistence.**
   - Craft file: written and read on the part's `ModuleWheelSteering` MODULE node as `steeringMode = Auto|Normal|Inverted|Off`
     — a key **this project chose** (no saved craft in the corpus census shows a steering-direction field; see Open
     question). Absent = Auto, so every existing craft loads unchanged in behaviour except the new Auto default.
   - Flight save: `PERIAPSIS_WHEEL_STEER` node, same shape as the other per-part maps.
   - Flight launch reads the craft value through a `CraftDeployStates` reader, in both session launch blocks.
4. **Menus.** A cycle button `Steering: Auto (inverted)` / `Auto (normal)` / `Auto (off)` / `Normal` / `Inverted` / `Off` — Auto shows what it
   resolves to.
   - Flight: a `PartActions` action (describe / execute / state), rendered by `PartActionWindows` as a normal action.
   - Editor: `EditorPartWindow.BuildModel` fills `m.Actions` with the same button (the shared `PartWindowView` already
     renders actions). Auto's resolved direction in the editor uses the draft's CoM.
5. **Harness.** `PeriapsisHarness.DescribeWheelSteering(vesselIndex = 0)` — per steerable wheel: part, mode, resolved
   sign, foot position along the nose axis relative to the CoM. Plus `SetWheelSteering(partNameOrId, mode)`.
   `TESTING.md` lines.
6. **Docs.** The steering rule in the wheel section of `docs/` that documents `autoSteeringAdjust` (find it via grep),
   and a known-bugs-free close.

## File Changes Summary

| Area | Files |
|---|---|
| Model | `sim/Craft/PartLaunchSettings.cs`, `sim/World/World.cs`, `sim/Save/FlightSave.cs` (+ snapshot) |
| Craft I/O | `sim/Craft/EditorAssemblyDraftCraftWriter.cs`, `sim/Craft/EditorAssemblyDraftCraftLoader.cs`, `sim/Craft/CraftDeployStates.cs` |
| Rule | `sim/Physics/GroundContactDynamics.cs`, `sim/Presentation/DemoFreePlaySession.cs` (contact elements, launch blocks) |
| Actions | `sim/Presentation/PartActions.cs` |
| UI | `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPartWindow.cs`, `unity/Assets/Periapsis/Scripts/Parts/PartActionWindows.cs` (only if the generic action path needs a tweak) |
| Harness | `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, `docs/TESTING.md` |
| Tests | new `tests/Periapsis.Sim.Tests/WheelSteerMode227Tests.cs` |

## Implementation Order

1. Milestone 1 (commit): model + rule + persistence + flight action + harness + tests.
2. Milestone 2 (commit): editor window button.
3. Live: `Aeris 4A` on the runway, `DescribeWheelSteering` (nose +1, mains −1), `Drive(0.3, 1, false, 6)` heading
   change vs. before; toggle a main gear to Normal in flight and see it crab again; editor: open a gear's window, cycle,
   save, reload, value kept.

## Verification

| Case | Expected |
|---|---|
| Unit: Auto behind CoM with / without `autoSteeringAdjust`, ahead | −1 / 0 / +1 |
| Unit: Off | 0, wheel rolls straight under full steer |
| Unit: Normal / Inverted override | +1 / −1 regardless of position |
| Unit: craft write → read round trip; flight save round trip | mode kept; absent key = Auto |
| Live `DescribeWheelSteering` on `Aeris 4A` | nose gear +1, main gear 0 (no `autoSteeringAdjust`) |
| Live turn at taxi speed | tighter turn, no sideways crab; mains Normal reproduces the crab |
| `dotnet test Periapsis.sln`, Unity console | green, 0 errors |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Auto now locks gear behind the CoM that has no `autoSteeringAdjust` | Low | Owner's request; Normal restores the old behaviour per wheel |
| Craft key is project-chosen | Low | Open question below; the loader can map a reference key later |
| Wheel near the CoM flips sign as fuel burns | Low | Auto re-resolves at each contact rebuild; set Normal/Inverted to pin it |

## Open question (research agent)

Does a saved craft in the reference carry a per-wheel steering-direction field on `ModuleWheelSteering` (e.g. an
invert flag), and what are its key and values? If so, the loader should read it instead of / as well as `steeringMode`.

## Outcome

Implemented by Sonnet over four rounds, each driven by a live finding:
1. All gear resolved Auto(off): the nose axis was body +Z, which is "up" on a hangar-built plane. It now uses the control
   frame's nose.
2. The nose wheel turned the plane **left** on a right command (pre-existing, every craft): the steer rotation had the
   wrong sign (`GroundContactDynamics.Heading`). Fixed; this reverses rover steering too, now matching the rudder.
   **Corrected by plan 278:** this "fix" made the craft turn left. It read the harness's heading (`east = up x north`, the mirrored sense) rising as a right turn,
   and the display's axis swap as a mirror that reverses turns; it is a relabelling, so a positive right-handed rotation about up is a left turn on screen in both heads. The rudder
   it matched was turning left too. Both now turn right (`docs/23` §1.4).
3. The `Aeris 4A` mains sit 0.18 m behind the CoM, so the editor (part origin) and flight (foot) disagreed, and burning
   fuel could flip them. Auto now resolves against the wheelbase midpoint (`[H]`).
4. Owner revision: without `autoSteeringAdjust`, a wheel behind resolves to Off, not Inverted.

Live (2026-10-14):
- `Aeris 4A`, `TaxiTurnReport(0.12, 1, 20)`: nose +1, mains 0 (Auto off). Heading +162° in 20 s, radius 63 m, crab 0.3°.
  - Mains forced Normal: crab 27.2°, heading +0.03° (the reported bug).
  - Rudder only: +1.1°.
  - Before the sign fix, with the nose wheel steering: −3.75°.
- `Prospector Rover`: front +1, rear −1; `Drive(0.6, 1, 10)` turns right.
- Editor (SPH, `Aeris 4A`): nose "Auto (normal)", mains "Auto (off)", matching flight. Cycling one main also sets its
  symmetry twin. The save writes `steeringMode = Normal` on all three; the reload keeps them.

Harness: `TaxiTurnReport`, `DescribeWheelSteering`, `SetWheelSteering`, `EditorPartWindowAction`, `EditorListEntries`.
`dotnet test`: Data 811, Sim 2345. Open question (craft key in the reference) stays for the research agent.

**Corrected by plan 228:** the four-way `steeringMode` was a project-chosen key with no evidence that the reference saves a mode; the reference saves `steeringEnabled`, `steeringInvert` and `autoSteeringAdjust`, which plan 228 now reads and writes.
