# Robotics step 7: the KAL-1000 controller (timelines and key frames)

**Status:** DONE in plan 459 (2026-10-21, [`../459-robotics-07-kal-controller.md`](../459-robotics-07-kal-controller.md); data and rules in `docs/39` section 5d). **Corrected by plan 459: the install does hold programs**: 5 of the 220 crafts save a KAL (8 modules, 24 axes), so the saved form below is the original's own, not ours (a track is an `AXIS` naming a part by `persistentId` and a field by its own name, with mirrors in `SYMPARTS` and a `timeValueCurve` of Hermite keys; the play head, speed, length, direction and loop mode are `sequence...` fields; 12 action ids), and the model changed with it: a length of 5 s the head runs whatever the keys, a speed in percent (0 to 100), curve keys with tangents (not a bare interpolation enum), a blade's `deployAngle` as a driven field. The step's behaviour is still `[H]` where the install is silent (below). The text under this line is the plan as written before the crafts were read; where it differs, plan 459 and `docs/39` 5d are right.

**Original status:** PLAN, mostly `[H]`: the install holds only the part (`controller1000`, `ModuleRoboticController`, EC 0.1, `mapActionsToSymmetryParts = false`, 0.01 t, 1000 funds, `TechRequired = advElectrics`), no program and no craft that uses one. Clean-room: the behaviour is from owner observation (roadmap section 7, observation 1 and a KAL walkthrough) and every rule below is `[H]` until then.

## Goal

A player opens the KAL's editor window, builds a timeline of key frames that drive fields of any servo or rotor (target angle or extension, speed, rotor RPM, motor, lock, and similar), picks a playback mode, saves it with the craft, and plays it in flight from the window or an action group.

## Model (to be confirmed by observation)

- **Axes.** A timeline has tracks, one per driven field of a part (the field's name from the part's tweakables: the step 3 rows), each a list of key frames (time, value, interpolation). Fields available are exactly those step 3 exposes.
- **Playback.** Modes `[H]`: once, loop, ping-pong, and a speed multiplier; a position (play head) in time; play, pause, stop (reset), and "to start / end".
- **Evaluation.** Each step the KAL advances the play head by `dt * speed` and writes the interpolated values into the driven fields as commands (not poses): the servos then follow by their own speed limits, so a program asking for a speed the servo cannot reach lags like any command. Interpolation `[H]`: linear or curve with tangents; the plan picks linear first, key-frame tangent shapes when the sample shows them.
- **Triggering.** A KAL's actions (Play, Stop, Pause, Play Forward/Reverse, Toggle) are assignable actions (plan 375) and are driven by a program's own events when the original has them.
- **Resources.** `ElectricCharge 0.1` per second while the KAL is powered `[P]`; with the pool empty the play head freezes.
- **Mapping.** `mapActionsToSymmetryParts = false`: a KAL action maps to the one part, not the symmetry set; the KAL's own key frames can target one part and its mirrors together by a window toggle `[H]`.

## Data (step 2's container)

`MODULE` child nodes of `ModuleRoboticController`: tracks (part reference by persistent part id, module ordinal, field), key frames (time, value, interpolation tangents), the play head, mode, speed, state. A reference to a part is by the part's id in the craft, rewritten on split, dock, rename (the plan 375 pattern for ids) and dropped with a warning when the part is gone.

## Editor UI

A KAL window (a normal window family): timeline view, a track list with an "add track" picker built from the vessel's robotic parts, key frame editing (drag, type a value, copy/paste), a playback bar. Tests are structural (rows exist, values round trip), screenshots at two resolutions as other plan harnesses.

## Checks

1. Round trip of programs: build N tracks, save, load, equal (including float to 1e-9) and play head.
2. Evaluation: a linear 2-key program drives a hinge target from 0 to 90 in 3 s; the servo follows at its speed limit; the final coordinate and time match the closed form.
3. Modes: loop repeats at the period, ping-pong reflects, once stops; pause holds; stop resets.
4. Command lag: a program faster than the servo's speed limit makes the servo trail it at its limit (no overshoot).
5. Action groups: a KAL Play on Custom01 plays in flight (the plan 375 key path).
6. A KAL with a dropped part reference loads, warns, and plays the remaining tracks.
7. Determinism, save/resume mid-play: same play head and poses to 1e-9.

## Risks

- Everything `[H]`: the window's layout, the field list, the interpolation set and the modes are to be taken from the owner's walkthrough; this step must not start before it. A minimal first plan (one track kind, linear, once/loop) is a safe cut if the observation is partial.
- Large programs: tracks are cheap (a sample per track per step); a bound of tracks per KAL and key frames per track is a named constant (for the 1000-key case the evaluator uses a cursor, not a search).
- Several KALs driving one field: last writer in part order wins, documented.
