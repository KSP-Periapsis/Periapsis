# 1994: the DMagic seismic thump's ray (which side is wrong)

**Status:** not fixed. No code changed; this plan records the measurements. Branch `1994-dmagic-thumper-geometry` from `origin/experimental-native-modssupport` (117f21df, plan 1992's head). Not pushed.

## Goal

Plan 1992 found `DMagicSeismicTests` failing alone (0 of 2) with the thump's ray starting about 0.70 m below the pad plane. Plan 1994 asked which side is wrong: the stand-in pose of the thumper (the `.mu` node DMagic reads, sampled by `ModelClipPlayer` per plan 1983) or the contact point (the pad plane from `GroundBelowMetres`). Goal: the two tests pass alone and after `AlarmClockModTests`, with a host-side fix.

## Answer in short

Neither side is shown to be wrong by itself, and the fix is not found. The thump's ray is cast from the thumper's casing (`ExtensionTransform`) after DMagic has itself rotated the arm and translated the casing. The casing's origin then lies 0.86 m below the pad plane, so the ray has no forward hit. The stand-in pose is internally consistent with the `.mu` data (checked below). The pad contact omits the hammer's thumper: the thumper's own mesh reaches 0.33 m below the pad plane at rest. Correcting the contact alone does not make the thump reach (the arithmetic below), so the contact is a real gap but not the whole cause. The open variable is the arm pose at the moment DMagic casts, which was not measured.

## What DMagic does (from its IL, token scan of `DMagic.dll`, no decompiled source)

- `OnStart` sets `ExtensionTransform` to the child named `ThumperCasing` and `RotationTransform` to `RotationTransform`.
- `rayImpact(bool, Transform t, scale, 3.86, out distance)` casts `Ray(t.position, -t.forward)` with layer mask 32769 and maximum distance `3.86 * scale`.
- `rotation(angle, speed)` sets `RotationTransform.localRotation = RotateTowards(localRotation, AngleAxis(angle, Vector3.right), speed)`.
- `extension(Vector3.forward, distance)` calls `ExtensionTransform.Translate(Vector3.forward * distance)` (Space.Self).
- `RunThumper` (coroutine): `scale = part.rescaleFactor * scaleModifier * modelTransform.localScale.y`. First cast from the rest casing gives `d0` (hit distance). If it hits, `distance = d0 - 1.41 * scale`, then the arm is rotated, the casing is extended by `distance`, and the thump is cast again from the casing.

## Measurements (`DMagicSeismicTests`, hammer alone, stand-in, metres, pad-plane height taken along the ground up)

| Quantity | Value | Source |
|---|---|---|
| Root (assembly origin) | (0, 0, 0) | probe, vessel root |
| Hammer root-local pose | (0.7, 0, 0), local rot (0.5, -0.5, -0.5, 0.5) | craft fixture |
| Ground up (UpInVessel) | (0.134, 0.988, 0.081) | probe `cast` line |
| `GroundBelowMetres` | 0.569 below the root along up (pad plane height -0.569) | probe `cast` line |
| Every local scale in the hammer tree | (1, 1, 1) | probe `lscale` |
| Rest casing position (ExtensionTransform) | (-1.039, -0.067, -0.444); height -0.241 | probe, pre |
| Rest casing forward | (-0.040, 0.997, 0.073) (= hammer up) | probe, pre |
| Thumper node position | (-1.030, -0.289, -0.460); height -0.461 | probe, pre |
| Thumper mesh lowest vertex | (-1.040, -0.734, -0.427); height -0.899 | probe, mesh |
| Casing-to-lowest-vertex in the `.mu` | 0.66 m (thumper node 0.22 m below the casing, its mesh 0.44 m below that) | probe |
| `scale` = 1.25 * 1 * 1 | 1.25; `1.41 * scale` = 1.76 | IL constants and probe |
| Cast 1 (rest), origin the casing, dir (0.041, -0.997, -0.072) | hits at 0.333 m | probe `cast` |
| `distance = 0.333 - 1.76` | -1.43 | IL |
| Cast 2 origin (after rotation and extension) | (-0.927, -1.275, -0.508); height -1.425; 1.22 m from the rest casing | probe `cast` |
| Cast 2 dir (0.808, -0.508, 0.297) | 58.8 degrees from the ground up; equals minus the casing's forward at that moment | probe `cast` |
| Cast 2 result | no hit: the origin is 0.86 m below the pad (t < 0) | probe, "can't impact the surface from here" |

Post-run (after 12 s): all arm nodes back at identity local rotation, `ThumperCasing` at (-1.038, -0.067, -0.448). The arm is at rest again by the end of the run; the thump (cast 2) happens earlier, inside the 12 s, when the arm is not at rest. Its pose was not measured.

## Which side

- **Stand-in pose: consistent.** The world positions compose from the hammer's craft pose and the `.mu` local transforms (`rootLocal` of every node agrees with its parent chain), all scales are 1, the arm nodes are identity at rest, and the thumper's mesh is where its node says. Plan 1986's finding (the sampled clip equals the curve values) still stands. No stand-in composition error was found.
- **Contact: incomplete.** `GroundBelowMetres` 0.569 is the lowest contact box (the pod's). The thumper mesh reaches 0.33 m below that plane at rest. The sim does not know the hammer's thumper is a contact, so the craft rests on the pod, not on the thumper. That is a physical gap and a real host-side inconsistency, but it is not the whole story (see the next item).
- **Counterfactual, not kept.** A ground plane through the lowest vertex of the vessel's model (`max(contact, deepest vertex)`, recomputed at each cast) made cast 2 hit, and the test filed 24 alone and 34.65 with a pod (the reference values). The plane moves down with the extended thumper, so the thump always meets it; the hit is an artefact, not a fix. Reverted.
- **Arithmetic for a fixed plane (not run).** With the plane fixed at the rest thumper tip (0.908 below the root, height -0.908), the rest casing is 0.667 above it, so `distance = 0.667 - 1.76 = -1.09`. The casing then sits 0.42 below the plane, and the cast misses. Correcting the contact alone does not make the thump reach.
- **DMagic's constant.** DMagic expects the casing's pivot to be about `1.41 * scale` (1.76 m) above the pad at rest. The `.mu` gives 0.66 m from casing to the thumper's lowest vertex. Either the real model is scaled by `rescaleFactor` (1.25: a 0.83 m tip, still short of 1.76), or the real stance is higher (a rover on wheels, not a pod on the pad), or the arm's extended pose at the cast is much higher than rest. The data here does not settle which.

## Open (what would settle it)

1. **The arm pose at cast 2.** Log `MainArm`, `RotationTransform` and `ThumperCasing` local rotations and positions, and the clip's normalised time, at the moment of `Physics.Raycast` (in the provider's cast path). The rest pose is not the thump pose.
2. **Whether the model is scaled by `rescaleFactor`.** In the game, `part.rescaleFactor` (1.25 here) may scale the part's model; the stand-in leaves the mesh at 1.0. Check how the stand-in and the Godot head place a part's model under its `rescaleFactor`.
3. **The regression point.** Plan 1616 (`d6e839ee`) passed with the hammer under the pod at identity; plan 1983 added clip posing (the first change to the arm's positions); from 1983 on the test fails at the thump. Not verified (a run of 1616's test on the current stand-in would show whether the clip alone breaks it).

## Checks

- `DMagicSeismicTests` alone (corpus and install `<modtest install>`, HEAD): 0 of 2 pass; both fail at the thump assertion (line 130 at HEAD).
- Pair in order (`AlarmClockModTests`, `DMagicSeismicTests`, HEAD): see the hand-back.
- Quick tier and `--no-incremental` builds: see the hand-back. The branch's only change is this plan.

## Outcome

Not achieved: the tests still fail alone and in the pair. What is achieved: the thump's origin and direction are traced through DMagic's IL to the casing (`ExtensionTransform`) after its own rotation and extension; the stand-in pose is checked against the `.mu` chain (consistent); the contact gap (the thumper is 0.33 m under the pad at rest, not a contact) is measured; and the next probe is named (the arm pose at the cast, and the `rescaleFactor` scale of the model).
