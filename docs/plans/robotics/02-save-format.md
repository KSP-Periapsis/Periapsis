# Robotics step 2: save format (`.craft`, `.sfs`, Periapsis flight saves)

**Status:** DONE (plan 432, 2026-10-20; the field names written are in `sim/Robotics/RoboticSettings.cs` `RoboticFieldNames`, all `[H]`, listed in `docs/39` section 3; the flight node is `PERIAPSIS_ROBOTICS`; the KAL program container is not reserved yet, step 7). Roadmap: [`README.md`](README.md). Mostly `[H]`: the install holds no craft or save with a robotic part (0 of 220 `.craft`, and none in the `.sfs` set), so the field names cannot be read from bytes.

## Goal

Every player-set value of a servo, rotor and controller survives the editor, `.craft`, launch, flight, `.sfs`, split and dock, and a file written by the original game loads with what this plan understands and loses nothing it does not.

## What is known

- Format container: the one config format (`01`). A part's saved state is `MODULE` nodes with `name = <module>` and fields, the same shape the writer already uses for deploy, thrust limit and variants (`EditorAssemblyDraftCraftWriter`).
- Plan 375: assignments of part actions live in the module's `ACTIONS` child, keyed by module ordinal, name and action name.
- Unknown fields: the loader today ignores modules it has no reader for. This plan makes "keep" explicit (below).

## Method for the unknown names

1. **First choice: owner sample** (roadmap observation 1): a craft and a save fragment with each module type, values written down. Then field names are `[C]` for what the sample shows (denominator: files in the sample).
2. **Until then:** the cfg field names are the working names. Evidence for that guess: the cfg's tweakable-looking keys are `targetAngle`, `targetExtension`, `softMinMaxAngles`, `softMinMaxExtension` (the same ones `ServoDragCubes` already reads), so the module most likely persists those and a few state fields (a locked flag, a motor-engaged flag, an inverted flag, a traverse speed, damper and spring settings). `[H]`. The Periapsis writer uses them and a Periapsis-only namespace `PERIAPSIS_ROBOTICS` in flight saves until the sample says otherwise, so nothing pretends to be the original's format.

## Design

- **Per-part record** `ServoState` (sparse dictionary on `WorldVessel`, like `LightStates`): current coordinate, target, speed setting, soft limits, locked, motor on, inverted, damper and spring multipliers; for rotors RPM target, current RPM, brake, direction; plus the part's node-set choice (`ModuleDynamicNodes`).
- **Editor draft entry** carries the same launch settings the part window edits (step 3); `EditorAssemblyDraft.UpdateLaunchSettings` already exists (plan 380).
- **Writer and loader** emit and read module fields in the cfg's own names; fields missing mean the cfg default (a craft written before this plan loads unchanged).
- **Kept unknowns.** A module node's unrecognised fields and child nodes are held verbatim on the entry and written back, so an original-game craft edited here and saved keeps its extra data. The test is round trip on every `.craft` the install holds (220 of 220) with the nodes compared textually, plus a hand-built craft per module type.
- **Vessel state in flight.** `World.BuildVesselNode` writes `PERIAPSIS_*` keys for the live coordinate and rate (step 4) and rotor spin (step 6); read back via `FlightVesselSnapshot`; carried through split, merge, rename, `KeepForParts`.
- **Controller program.** Child nodes of the KAL's `MODULE` (step 7 defines their content); this step reserves the container and the round trip of unknown children.
- **Action assignments.** Servo actions are named by the `[H]` list in the roadmap section 5; they use plan 375's key (ordinal, module, action) and so need no new storage.

## Checks

1. Round trip: servo, rotor and controller modules built by the editor write, reload and compare equal (N of N modules, all fields).
2. Original-style fragment (once the owner sample exists) parses with zero unknown fields; until then the test fixture is hand-written and labelled `[H]`.
3. Launch of a craft without servo settings is bit-identical to before (the stock-craft invariant).
4. A save/resume mid-flight with a moved servo returns the same coordinate to 1e-9 and the same pose.
5. Split through a servo, dock two crafts with servos: each part's record follows its part (count before = count after).

## Risks

- Field names wrong: isolated to one name table; switching names is a one-file change and a migration for Periapsis saves written with working names (version number in `PERIAPSIS_ROBOTICS`).
- Large sparse records on crafts with hundreds of rotor nodes: records only for parts with a robotic module (21 part types).
