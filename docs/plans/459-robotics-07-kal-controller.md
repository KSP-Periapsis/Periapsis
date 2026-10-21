# 459-robotics-07-kal-controller.md - Robotics step 7: the KAL-1000 controller

**Status:** DONE (2026-10-21). Shared `data/` and `sim/` rules and the Godot head (Unity frozen, ADR-017). **Branch:** `459-robotics-07`. Roadmap: [`robotics/README.md`](robotics/README.md), step doc [`robotics/07-kal-controller.md`](robotics/07-kal-controller.md). Builds on plans 432 (steps 1 to 4), 449 and 458 (steps 5 and 6) and 375 (action groups). The saved form, the field names and the rules are in [`docs/39`](../39-robotic-parts.md) section 5d.

## Goal

A player opens the KAL's window, builds a timeline of key frames that drive fields of servos, rotors and blades (a target angle or extension, a speed, a rotor's rpm and torque share, a blade's deploy angle, a lock, motor or direction), picks a loop mode and a speed, saves it with the craft, and plays it in flight from the window or an action group.

## Problem

The step doc was written as if the install held no program and no craft that uses a KAL ("every rule `[H]`, the saved form ours"). The install does: **5 of the 220 crafts save a `ModuleRoboticController`, 8 modules, 24 axes**, so the saved form, the field names, the 12 action ids and the shape of a key frame are the original's own and readable (`[C]`), and a model built on the step doc's guesses (a bare interpolation enum, a length from the last key, a speed multiplier up to 8, a pitch on the rotor) would not have read the install's crafts at all. The step doc's behaviour (what the head does at the end, what a switch's key frame is, what a stop does) is still silent, so it stays `[H]`.

## Solution

- **`sim/Robotics/KalProgram.cs`**: `KalConstants` (every number, `[C]`/`[H]` marked), `KalField` (target, speed, torque limit, deploy angle, three switches), `KalKey` (time, value, in and out tangent, a tangent mode read from the numbers), `KalTrack`, `KalProgram` (tracks, loop mode, speed as a share of full, length default 5 s, the module's other content kept as text), `KalState` (program, play head, run, direction), `KalPlayback` (the closed-form playback: Hermite evaluation by binary search, `Advance` in once, repeat and ping-pong, play, pause, stop, toggle, seek, flip, cycle the mode, `Apply` into a servo's settings) and `KalTargetPart` (what the window may drive: a servo or rotor, or a blade).
- **`sim/Robotics/KalCodec.cs`, `KalTargets.cs` (`KalAxisNames`)**: the original's saved form, read and written (`sequence...` fields, `CONTROLLEDAXES`, `AXIS`, `SYMPARTS`, `timeValueCurve`), a part named by `persistentId` (or a part value), the unknown rest of the module kept; the flight record (`KAL` in `PERIAPSIS_ROBOTICS`).
- **`sim/Robotics/KalEdit.cs`**: the window's edits, pure and bounded (add and remove a track, add, set, move, remove and paste a key; tracks settle their keys' tangents).
- **`ServoState.Kal`**: the KAL's record rides in the servo dictionary (`WorldVessel.ServoStates`), so a save, a split and a dock carry it like every servo record; a dock renames the parts a track names (`World.RenameServoStates`).
- **`DemoFreePlaySession.Kal.cs`**: `StepKals` (before `StepServos`: a playing KAL advances its head, writes the values at it into the settings it drives, draws its charge, freezes with the pool empty, warns once about a missing part), the actions (the 12 of the install, plus the editor request), `GetKalInfo`, `GetKalTargets`, `SetKalProgram`, the part window's KAL line.
- **Craft**: `PartLaunchSettings.Kal`, the draft's `SetKalProgram` (one entry, never a symmetry set), the loader's pass 6b (persistentId to entry id), the writer (the program in the module, `persistentId` on the driven parts), `ActionCatalogue` (12 actions in the install's own ids), `ApplyCraftServoStates` (a launched craft's program and saved play state).
- **Godot**: `KalWindow` (playback bar, mode and speed, the add-track picker with "with mirrors", the timeline `KalTimeline`, the key frame editor, the length), `KalHosts` (editor and flight), `EditorPartWindows.OpenKal`, `PartWindows.OpenKal`, the `kal` harness scenario (`KalCheck`).

## Decisions (each `[H]` unless marked)

- **Length and speed, `[C]` defaults.** The head runs the whole `sequenceLength` (5 s in all 8 saved modules), however short the keys; the value holds after the last key. Speed is a percent (100 in all 8; the part's own zero and full actions name the ends), a share 0 to 1 here.
- **Curve keys are Hermite keys `[P]`.** `key = t v in out`, tangents in value per second: in the install 92 of 166 keys are straight-line keys (the tangents equal the neighbours' slopes) and 74 are free. The model keeps the four numbers and a mode derived from them, so a stock program reads and writes back to the bit and an edit re-straightens only the keys that were straight.
- **A blade's deploy angle is the rotor's pitch.** The stock programs drive `deployAngle` of the blades (16 of 24 axes); plan 458's pitch is the rotor's. A `deployAngle` track on a blade sets the pitch of the rotor that carries it, as the angle over the blade's `ctrlSurfaceRange`.
- **Switches are ours.** No stock program drives a lock, motor or direction, and `CONTROLLEDACTIONS` is empty in all 8 modules, so the original's saved form of an action key frame is unknown. A switch is an axis of the settings' own names with a step key (an infinite out tangent), `[H]`, written only by this build.
- **Mirrors.** A stock row names its mirrors in `SYMPARTS`; the model keeps one track per part (read as one each, written one `AXIS` each). The window's "with mirrors" adds a track for each part of the part's symmetry set (the editor; in flight just the part). A KAL's own program is not fanned out over a symmetry set of KALs (`mapActionsToSymmetryParts = false`).
- **Part ids.** A craft file names a part by `persistentId`; the editor writes one on the parts a track drives (the numeric suffix of their part value). A part value also resolves.
- **Stop resets, forward and reverse set the direction and play, the loop-mode action cycles.** The step doc's "stop (reset)"; the install names the actions and does not say what they do.
- **Not modelled, kept as read:** `AXISGROUPS` (the play head and speed bound to an axis, `sequencePosition` on `MainThrottle`), the window's place and size, `CONTROLLEDACTIONS`.

## Findings from the install (each corrects the step doc or the roadmap)

- 5 of the 220 crafts hold a KAL (Val-Thopter 1, Seahawk 1, Kerbodyne Rotodyne 3, Butterfly Rover 1, Jeb's Quadtaxi 2): 8 modules, 24 axes (`deployAngle` 16, `rpmLimit` 6, `servoMotorLimit` 2), 76 tracks once the mirrors are counted; all 8 at rest, once, forward, 100 percent, length 5 s, all `CONTROLLEDACTIONS` empty.
- The 12 action ids (`TogglePlayAction` ... `SequencePlaySpeedFullAction`) are in every saved module's `ACTIONS` node.
- A `PART` node carries a `persistentId` and every `MODULE` of it too; an `AXIS` names the part by the first and the module by the second.
- `servoMotorLimit` on a rotor is a percent (100 saved, 10 on two rotor engines), the same field the saved rotor modules use for the torque share (plan 458).

## Verification

| Check (step doc) | Result |
|---|---|
| 1. Round trip | the 8 stock modules read with every part found (0 dropped), written back and read again equal to the bit (`KalInstall459Tests`); a synthetic program of 6 tracks with awkward doubles, all three tangent modes and extra module text through the text form and the flight record bit for bit; a draft through the craft writer and loader (track parts through `persistentId`, mode, speed, length, keys) |
| 2. Evaluation | a linear 2-key program drives a hinge target from 0 to 90 in 3 s; a servo faster than the program stands within one step of it (45 at 1.5 s within 1 degree) and ends at 90 to 1e-9 |
| 3. Modes | once ends having written the last values and stops; repeat is `t mod L` for four step sizes (0.02, 0.37, 1.3, 9 s); ping-pong folds at `2 L` and one 11 s step equals 550 small ones; pause holds, stop resets and writes once, a seek writes once; the same in a flight session |
| 4. Command lag | a hinge limited to 20 deg/s under a 30 deg/s program trails it, never goes past the program's value over 150 steps (worst excess <= 1e-9), is at 60 degrees at 3 s and at 90 at 4.5 s |
| 5. Action groups | `SequenceForwardAction` on Custom01 plays in flight (`TriggerActionGroup`); the 12 ids are the install's own, in order |
| 6. Dropped part | a track whose `persistentId` finds no part is dropped at load; one that goes missing later is skipped with one message and the other track plays |
| 7. Determinism | a KAL saved mid-play through the flight record and put on a second session matches the straight run (play head, joint coordinate, the posed part) to 1e-9; the flight save text holds the program and comes back equal; a split keeps the KAL with its part |
| 8. The install (extra) | the 5 stock crafts launched, every KAL played forward for 5.5 s at 60 Hz: all 8 stop at 5 s, the last key values of all 76 tracks stand in the rotors' targets, torque shares and the carrying rotors' pitches |
| 9. The window (extra) | `-harness kal` on the Rotodyne at 1280x720 and 1920x1080: the part window's KAL line and actions, the KAL window's lanes equal the program's tracks, add a track (and refuse a duplicate), add, type, drag, copy, paste and delete key frames, a typed value held to the field's range, mode, speed, length, play, pause, stop, play through: pass at both, the window inside the screen under the top bar |

## Not done

The key frames of actions (no saved form to read), the axis bindings of the play head (`AXISGROUPS`), a curve editor with tangent handles (the tangents are typed), a KAL driving soft limits or the drive multipliers, the KAL of a vessel that is not controlled, the original's own behaviour at the ends of the program and for a switch's key frame (owner walkthrough, roadmap section 7).

## Outcome

See the merge report. Constants to swap when the owner supplies observations: `KalConstants`, and the rules in `KalPlayback`.
