# 396-deployed-drag-cubes.md - the last drag-cube label families

**Status:** DONE (2026-10-19).
**Branch:** `396-deployed-drag`
**Picks up:** backlog `deployed-drag-cubes` (what plans 050, 111, 125, 193, 208, 209 left). Neighbours: 332 (deployables, extended parts
get colliders from the deploy-blended cube), 378 (fairing deploy; the shell cube leaves at deploy).

## Goal

Every part whose drag cubes describe a state flies the cube of its state, from the install's own data, with nothing decided by
guesswork where the data decides. The backlog said the remaining sets were "blocked on research"; the install settles three of the four
from the cubes and part configs alone (`[C]`/`[P]` below), so no reference-game observation is needed to ship them.

## Census (re-run, `DragCubeLabelCensus244Tests`, 498 part entries, 155 with more than one label)

| Open set | Parts | What the data says | Decision |
|---|---|---|---|
| `ACTIVE_A\|ACTIVE_B` (ISRU, orbital scanner), `ACTIVE_*\|DEPLOY_*` (drills, deployed-science station, 5) | 7 | Every cube of one part has the **same** total face area (checked to 1 % on all 9 parts with both prefixes; 0.2 % at worst) and the same extent | `[C]` which label flies cannot change drag. No state is read; the existing fixed choice stays (the deploy families of plans 193/208 are untouched). `DragCubeStateless396Tests` pins the equality |
| `0\|50\|100` | 7 (3 hinges, 4 pistons) | Piston cubes grow linearly in the axis (0.76, 0.97, 1.19 m2; extents 0.6, 0.8, 1.0); hinge `50` is the right-angle fold (2.09 m square). Hard limits 0..180 deg, 0..1.6 m etc. | `[P]` label = percent of `hardMinMaxLimits`. A servo flies its launch position: the module's `targetAngle` / `targetExtension` (absent: the low end) as a fraction of the limits (hinge_03: 90 of 0..180 = `50`; piston: `0`), blended between the stored positions. The sim does not move servos, so there is no state to follow |
| `0\|1[\|2]\|Clean\|Fairing` | 11 | `Clean` equals variant `0` exactly in all 11 (area to 0.1 %); `Fairing` is `Clean` plus the shroud; variants 1 and 2 are shroud-less bodies (the large engine's `Mid`/`Bare` still keep a jettison shroud in the config: `fairing`/`fairingSmall`) | `[C]` default variant with something on the fairing node = `Fairing` exactly (already so). `[H]` other variants with a node occupied = the variant's cube plus the shroud's contribution `Fairing - Clean`, face by face. Unoccupied: the variant's own cube (plan 209) |
| `TypeA`..`TypeI` | 2 | Nine size classes of asteroid and comet | Left open: Periapsis has no such vessels; nothing picks the type |

## Solution

- `ServoDragCubes` (sim/Aero): `InitialFraction(definition)` and `ForFraction(cubes, f)`.
- `DragCubeBlend.WithShroud(variant, clean, fairing)`.
- `DragOcclusion.Compute` builds both once per part list and returns them in a new `VesselDragOcclusion.StaticCubes`; `VesselAeroSampler.ResolveCube` reads it after `ShellCubes` and `CubeOverrides` and before the label. Per-step deploy overrides keep winning, so the session's cache of deploy blends (plan 111, large-craft work) is untouched.
- Docs: backlog stub trimmed to the TypeA..I set; `questions.md` items 1 to 3 deleted (answered by data).

## Not done

- Servo positions that change (robotics are not actuated); a saved `.craft` servo angle is not read.
- Shipped-game drag readings for a shrouded non-default variant would turn `[H]` into `[C]` or replace the rule.

## Outcome

- `DeployedDragCubes396Tests` (6, one install-backed: `hinge_03` flies its `50` cube, `piston_01` its `0`, the large engine with a tank on its node flies `Fairing` for `Full` and variant + `Fairing - Clean` for `Mid`/`Bare`) and `DragCubeStateless396Tests` (3, install-gated: ACTIVE/DEPLOY areas equal on 9 parts, `Clean` = variant 0 on 11 of 11, exactly 7 `0|50|100` parts, all under Robotics).
- Existing drag-occlusion and variant tests unchanged. Full results in the merge report.
