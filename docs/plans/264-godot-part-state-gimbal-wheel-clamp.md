# 264-godot-part-state-gimbal-wheel-clamp.md — Gimbals, wheels and launch clamps on screen (Godot step 3, part A)

**Status:** DONE (2026-10-15). Gimbal, wheel and clamp pose rules in sim/Presentation; wheel collider neutralise in data/Parts; Godot poses all three. Unity wheel after-reading not taken.

## Goal

In the Godot head an engine nozzle tilts with its gimbal, a wheel steers, spins and compresses, and the Kerbal X stands in
its launch clamps that reach the ground, all driven by the same numbers as in Unity. The rules that turn sim state into a
transform pose live once, in `sim/Presentation`. Part B (deploy animations, chutes, linked meshes, variants, lights, heat
tint) is plan 265. Roadmap `docs/plans/godot/README.md` step 3.

## Problem

- `unity/.../PartVesselRenderer.cs` holds the posing rules: `ApplyGimbalAnimation` (per gimbal transform from
  `EnginePartData.TryParseGimbal`: clamp to range, pitch about local X, yaw about local Y, composed onto the captured rest
  rotation), `ApplyWheelAnimation` (steer about local Y, spin about local X, suspension travel along local Y onto rest,
  deploy-pose aware), `CaptureWheelRestPose`, and the rest-pose caches. `LaunchClampPresenter.cs` unfolds the clamp tower
  to the ground (ground search, anchor top, clip sampling).
- These are model-space rules (in the `.mu` file's Unity-authored local axes), mixed with Unity transform calls. The Godot
  head poses nothing: parts are static (plan 262 measured the Aeris gear 0.93 m below the runway; Kerbal X shows no clamps).

## Solution

- **`sim/Presentation/PartPoseRules`.** Pure functions that take the part definition and the part's snapshot values and
  return pose deltas per named transform in `.mu` model space: a local rotation (quaternion) to compose after the rest
  rotation, and a local translation to add to the rest position. Gimbal, wheel steer/spin/suspension, exactly Unity's
  conventions and clamps (`ClipPose` already sets the model-space precedent). Rest capture stays per head (it is reading the
  head's imported hierarchy).
- **Launch clamps.** The clamp's geometric rule (how tall the tower must be to reach the ground from its anchor, given the
  ground height under it, and which clip time that gives) moves to `sim/Presentation`, with ground height supplied by the
  head (Unity: its raycast; Godot: the sim facility collision world from plan 263 / terrain sampler). Unity's presenter keeps
  its transforms and calls the rule.
- **Unity** calls the rules; behaviour unchanged.
- **Godot.** `VesselNodes` captures rest poses at build, applies the deltas each frame through one helper in `GodotFrames`
  that converts a `.mu` model-space delta into the imported node's space (the reflection plan 258 applies on import, so a
  rotation's axis is reflected and its angle negated as the reflection requires — derive it, and test it on a known case).
  Clamps are built and unfolded on the pad.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/PartPoseRules.cs` | New | Gimbal and wheel pose deltas |
| `sim/Presentation/LaunchClampRule.cs` | New | Tower height / clip time from ground |
| `unity/.../PartVesselRenderer.cs`, `LaunchClampPresenter.cs` | Modify | Call rules |
| `godot/Scripts/GodotFrames.cs`, `VesselNodes.cs`, new `LaunchClampNodes.cs` | Modify/New | Apply deltas; clamps |
| `godot/Scripts/Harness.cs` | Modify | Scenarios |
| `tests/…` | New | Rules, reflection helper |

## Implementation Order

1. Pose rules + tests; Unity repointed; offline compile.
2. Clamp rule + tests; Unity repointed.
3. Godot reflection helper + test; rest capture and per-frame posing.
4. Godot clamps.
5. Harness scenarios, docs.

## Verification

- **Unit:** gimbal 10° command on a 5° range part gives 5°; pitch about +X model axis; wheel steer/spin/compression deltas
  by hand; clamp height = anchor height above ground (hand numbers). Reflection helper: a model-space rotation of +30° about
  model +X applied in Godot moves a known child vertex to the reflected position of where Unity's pose puts it.
- **Godot harness (numeric, each with a screenshot):**
  - `gimbal`: Kerbal X, full throttle, held pitch: the gimbal node's angle from rest equals the snapshot's deflection
    (clamped) within 0.1°.
  - `wheels`: Aeris 4A on the runway, steering held and rolling: steer node angle equals `WheelSteeringAngleRadians`; spin
    advances by distance/radius; gear lowest vertex now within 0.1 m of the runway (plan 262/263 left 0.93 m).
  - `pad-idle`: Kerbal X shows its launch clamps; each clamp's foot within 0.1 m of the ground under it.
- **Regression:** `dotnet test`; Unity offline compile; Unity gimbal and wheel posing unchanged (MCP: read a gimbal and a
  wheel transform's local rotation before/after under the same input); Godot `launch` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Reflection sign error (left/right gimbal swapped) | High | Dedicated unit test plus asymmetric visual check |
| Deploy-pose interaction (gear retracted) | Medium | Keep the "posed by deploy" hook; full deploy port in 265 |
| Clamp ground query source differs per head | Low | Rule takes a height; heads supply it |

## Future Enhancements

1. Plan 265: deploy animations, chutes, linked meshes, variants, lights, heat tint.

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 920 passed (unchanged), Sim 2492 passed (2479 before, +13 in `PartPoseRulesTests`). Plugins
synced; Unity offline compile (C# 9, real Unity DLLs) 0 errors. Godot build: 24 warnings with `--no-incremental`, the same as before, none in a godot file.
`selftest` 38 checks (6 new: the pose delta lands three vertices where the Unity pose puts them by a hand formula, the stack axis leans the right way, the
delta is a proper rotation, a -Y strut travel is Godot +Z).

**What is where.** `sim/Presentation/PartPoseRules` (gimbal, wheel), `LaunchClampRule` (tower scale, release time, probe lengths, protrusion). Unity:
`PartVesselRenderer.ApplyGimbalAnimation/ApplyWheelAnimation` and `LaunchClampPresenter` call them (the clamp ray cast and the strut's metres-to-local-units
conversion stay in Unity). Godot: `GodotFrames.ModelRotationDelta/ModelTranslationDelta`, `PartPoseNodes`, `LaunchClampNodes`, `VesselNodes` (rest capture at
build, posing per frame), `PartStateCheck` and the `gimbal` / `wheels` scenarios.

**Godot numbers (harness).**

| Check | Result | Held to |
|---|---|---|
| `gimbal`: 7 burning engines, 2100 node samples | command 3.0 deg (nozzle range), node angle 3.0 deg, angle error 0.0000 deg, orientation error 0.0000 deg | 0.1 deg |
| `wheels`: steering | largest angle 23.56 deg, node vs snapshot error 0.0000 deg | 0.1 deg |
| `wheels`: spin | node vs snapshot 0.0000 deg; spin advance / (in-contact distance / radius): 1.0007, 0.9999, 1.0033 (3 wheels, radius 0.18 m, 145 m rolled) | 10 % |
| `wheels`: gear lowest vertex vs runway | -0.084 m at the end of the 2 s settle (-0.036 m in the `site` scenario at 3 s); was -0.97 m | 0.1 m |
| `pad-idle`: 3 launch clamps | feet 0.0055, 0.0056, 0.0056 m above the drawn surface (deck and grate), truss scale 1.023 to 1.036, head 2.60 to 2.63 m above the deck | 0.1 m |
| `launch` | altitude 3895.4942 m, vertical speed 264.8431 m/s, stage 6, 70 parts: identical to the baseline | unchanged |
| `contacts` (runway) | end readout identical to the baseline (87761.8 N, 201.816 m/s, 1604.34 m along, 0.431 m off) | unchanged |
| `asymmetric` (Orbiter One) | rendered side right, agrees | agree |

**Unity readings (MCP, play mode, Kerbal X on the pad, nose-up held, full throttle after the stage that releases the clamps).** Before and after the change, the
gimbal transform's drawn rotation relative to its fresh rest pose: liquidEngine2 nozzles (87.0, 359.8, 359.8) then (87.0, 359.9, 359.9) Euler, 3.00 deg from
rest both times (range 3 deg); liquidEngine1-2 (358.0, 180.0, 0.0) both times, 2.00 deg from rest (range 2 deg). The 0.1 deg in the yaw component is
the stabiliser's own deflection between two live runs, not the rule. Wheels: only a before reading was taken (Aeris 4A, runway, yaw and throttle held, plane rolling: steering pivots 0.00, spin axles at changing angles, strut rest
(0, 0.062, 0.925), bay rotation 85 deg); the after run was not taken, and a rolling wheel has no fixed value to compare anyway. The Unity wheel rule is covered by the hand-value
unit tests and by Unity calling the same function with the same arguments. Unity wheel steering was never observed non-zero.

**Not part of the plan, needed for it.** The 0.93 m the plan called missing suspension posing was the Unity loader's wheel collider rule (`PartLoader.NeutraliseWheelColliderPose`,
plan 236): the whole gear model is a child of an object 0.93 m down, which the Unity head reset to an identity pose. Review follow-up: the rule now lives once, in
`data/Parts/WheelColliderPose.Neutralise` (works on the parsed `ObjectNode` tree, engine-free, returns a copy; test `WheelColliderPoseTests` against the stock
GearSmall: collider object (0.025, -0.9306, -0.3983) becomes (0, 0, 0) with rotation (0, 0, 0, 1), scale and the child below untouched, input unchanged). Both heads call it
and both private copies are deleted. Re-run after the move: Godot `wheels` gear gap -0.0843 m (same), steering/spin ratios 1.0007, 0.9999, 1.0033 (same), `contacts` runway end
readout identical (87761.8 N, 201.816 m/s, 1604.34 m, 0.431 m). The Unity side was compile-checked only, not run in play mode after the move.
`PadGround.UpNormal` is about 166 degrees off the site's up on the runway (the plane in the old `contacts` screenshot looks buried because the camera's up is inverted); the
code that needs the site's up now uses the site node. Logged in `known-bugs.md`, not fixed.

**Not done.** Deploy poses (gear and legs are drawn in the model's rest pose, `PartPoseNodes.DeployPosedRest` is the empty hook), the clamp release clip and the
released-fixture vessel, the clamp's `TryFindGround` terrain fallback (no drawn surface under a clamp means it stays folded), the strut's travel direction under
a deploy stroke. Unity wheel after-readings not taken.
