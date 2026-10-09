# 095-one-pad-rest-rule.md — Everything rests on its part boxes, and the screen draws where the sim rests

**Status:** DONE (2026-10-09). Primary, pad, pieces and the contact path's rigid check all rest on part boxes
(clamps excluded); the renderer's ground residual is gone. Deferred: the slow tilt after release (known-bugs).
**Branch:** `095-one-pad-rest-rule`
**Fixes:** known-bugs "A rocket on the pad rests by AftClearance, its pieces by their spheres".

## Goal

A rocket on the pad stands on its engines. Releasing the launch clamps at zero throttle moves nothing that rests on
the deck. A part that drops off, on the pad or on terrain, comes to rest with its own bottom on the ground, not
floating above it. The drawn craft is where the sim says it is, with no separate on-screen correction.

## Problem

Measured live on stock `Kerbal X` on the pad with the new `PeriapsisHarness.RestHeights` readout. Heights are above the
pad deck plane along local up, in metres:

| Part | origin | sphere bottom | box bottom | mesh bottom |
|---|---|---|---|---|
| `launchClamp1` (×3) | 1.810 | -2.245 | -1.943 | -4.027 (truss stretched to the ground) |
| `liquidEngine1-2` (centre engine) | 1.931 | -0.826 | **-0.008** | **0.024** |
| `liquidEngine2` (boosters) | 2.143 | 0.975 | 1.356 | 1.678 |
| `Rockomax32_BW` | 4.856 | 2.262 | 2.958 | 2.957 |
| `fuelTank` | 3.958 | 2.677 | 3.018 | 3.018 |

"Box" is the part's drag-cube bounding box (`DragCube.Extent`/`Centre`), rotated with the part. "Sphere" is the
collision sphere that box gives (`VesselCollisionShape.Derive`, radius = half the box diagonal).

Three findings:

1. **The sim already rests the rocket correctly, by coincidence.** `PadRestBodyFixedPosition` = deck + `AftClearance`
   (7.85 m). `AftClearance` is the lowest part origin plus its bottom attach node (plan 093). That happens to be the
   centre engine's bottom, and its box and mesh agree with it to 3 cm. Clamp release changes nothing in the sim:
   `aboveDeck` stays 7.85.
2. **The screen draws it 1.94 m high.** `PartVesselRenderer` measures a "ground residual" once per layout: the lowest
   rendered mesh point minus `-AftClearanceMetres`, i.e. -1.943 m, taken from the clamps' unstretched bottoms. It shifts
   the vessel root up by that much, permanently (plan 080 makes split pieces inherit it). After release the rocket
   hangs 1.5–1.9 m above the pad on screen with nothing under it (capture `unity/Temp/captures/rest-released.png`). The
   shift also moves the drawn root off the centre of mass, which is the rotation pivot.
3. **Spheres are the wrong measure for resting.** A bounding sphere reaches below its box by up to 2.6 m for a wide,
   short part (the centre engine: sphere -0.826, box -0.008). Pieces (`PieceClearance`) and a landed primary off the pad
   (`LowestPointBelowComMetres` → `GroundClearance`, plan 065) rest on spheres, so they float by that amount. The
   2026-10-09 known-bugs readings (sphere clearance 10.09 clamped, 8.69 released) are this overshoot, not geometry.

## Solution

**One rest rule: the lowest point of the parts' boxes.** A new pure function next to
`VesselCollisionShape.ClearanceBelowCentre` returns how far the lowest drag-cube box reaches below the CoM along an up
vector, at an attitude. It uses the same frame chain as `ClearanceBelowCentre` (assembly → body → attitude). Each box
is the part's `DragCube` box, with its centre and three axes rotated by the part's `LocalPose.Rotation`. A box's
reach along up is the sum over its axes of |axis·up| × half-extent. Parts can be excluded by name. A part with no cube
counts as a point at its origin.

- **Launch clamps never count.** A clamp's tower stretches to the ground, so the clamp cannot lift the craft. Exclude
  the session's launch-clamp part names (`_launchClampPartNames`) from every rest clearance. With clamps excluded,
  `Kerbal X`'s pad rest is the centre engine's box, -0.008 m from today's: the clamped rocket does not move, and nothing
  drops at release.
- **Primary everywhere.** `LowestPointBelowComMetres` uses the box rule (spheres stay the fallback when there are no
  extents, then `AftClearance`). That covers terrain and facility rest (plan 065's `GroundClearance`) and every
  diagnostic that reads it.
- **Pad rest.** `PadRestBodyFixedPosition` is the deck plus the primary's **pad rest clearance**, not `AftClearance`.
  That is the box clearance at the craft's held attitude, cached per primary part list (re-measured when parts split
  off or are destroyed). It falls back to `AftClearance` when the session has no part extents, so tests without a
  catalogue keep today's numbers. `PinToPad` uses the same property instead of rewriting the sum. Spawn on the pad
  must land at the same radius (it already reads `PadRestBodyFixedPosition` in one path, so make every pad path read
  it).
- **Pieces.** `PieceClearance` uses the box rule. A booster dropped on the pad then falls onto its own engine.
- **Spheres stay for collisions.** Impact cascade, facility sweeps and contact checks keep spheres. This plan changes
  where things rest, not what they hit.
- **Renderer: no ground residual.** Remove the residual measurement, its inheritance by part id (plan 080), and the
  root shift in `PoseRoot`. The root is drawn at the sim's CoM. The harness readouts that printed the residual stop
  printing it. `RenderVesselSnapshot.AftClearanceMetres` loses its last consumer: delete it and its adapter
  computation.

Runway spawn (`RunwaySpawnClearanceMetres` + `AftClearance`, plan 088) is out of scope: the craft settles from there
by the landed rules, which now use boxes.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Physics/VesselCollisionShape.cs` | Modify | Box clearance function |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | `LowestPointBelowComMetres` on boxes; pad rest clearance; `PadRestBodyFixedPosition`/`PinToPad`/spawn read it; diagnostic `DescribePartRestHeights` (added during investigation) |
| `sim/Presentation/DemoFreePlaySession.Debris.cs` | Modify | `PieceClearance` on boxes |
| `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs` | Modify | Drop `AftClearanceMetres` |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Remove ground residual |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `RestHeights` (added during investigation); `ReleaseReport`; drop residual prints |
| `tests/Periapsis.Sim.Tests/RestRule095Tests.cs` | New | Box clearance and pad rest tests |

## Implementation Order

1. Milestone 1 (sim): box function and tests, then the primary/pad/piece wiring, then tests on a real stock craft.
   `dotnet test` green.
2. Milestone 2 (Unity): remove the residual, harness `ReleaseReport`, live checks.

## Verification

- **Unit.** The box function against hand values: an unrotated 1×2×1 box at the origin reaches 1.0 m, rotated 90°
  about X it reaches 0.5 m, and an excluded name is ignored. For stock `Kerbal X` (corpus test,
  `KspCorpus.InstallRoot` guarded) the pad rest clearance is within 0.05 m of the centre engine's box bottom, and
  differs from `AftClearance` by less than 0.05 m.
- **Live (harness).**

| Check | Expected |
|---|---|
| `RestHeights` on the pad | lowest box above deck in [-0.02, 0.02], clamps aside |
| `ReleaseReport` (release at zero throttle, 3 s) | primary radial move < 0.05 m; drawn centre engine bottom within 0.1 m of the pad collider |
| Capture after release | engine bell on the pad, no gap |
| Drop the boosters on the pad | each booster ends with its box bottom within 0.05 m of the deck |
| Terrain: `DropTest` of a pod | rests with box bottom on terrain, not floating by the sphere overshoot |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Parts whose drag cube is far from the mesh | Low | The table above agrees to 3 cm for engines and tanks; `RestHeights` prints both columns |
| Landed craft now sit lower, so spheres reach into the ground | Medium | Spheres overshoot boxes, so a resting craft's lowest sphere is below the surface. Check that the landed hold does not read that as an impact every step (the rover graze entry in known-bugs is the same pattern) |
| Removing the residual shows real mesh-vs-sim mismatches | Low | That is the point; they get logged rather than hidden |

## Future Enhancements

1. `VesselCollisionShape.Derive` adds `DragCube.Centre` without rotating it by the part's rotation; a radially
   mounted part with an off-centre cube gets its sphere in the wrong place.
2. Runway spawn on the box rule.

## Outcome

Live, stock `Kerbal X` on the pad (harness `RestHeights`, `ReleaseReport`, captures `unity/Temp/captures/095-*.png`):

| Check | Measured |
|---|---|
| Clamped: centre engine box / mesh bottom above deck | 0.000 / 0.032 m; clamps stand on the deck, truss scale 0.985 (was 1.747) |
| Release at zero throttle, 1–3 s | primary radial CoM move 0.014 m (CoM moves up because the clamps' mass leaves); engine box -0.008 m |
| Boosters staged on the pad, 5 s | each booster's box bottom -0.001 / -0.002 m, mesh 0.056 m; capture shows them standing on their engines |
| Primary after boosters drop | box -0.013 m above deck |
| `DropTest` 80 m off the pad at 1 m/s | aboveTerrain 8.32 = box clearance 8.32 |

Corpus test: `Kerbal X` pad rest clearance 7.858 m against `AftClearance` 7.850 m; radius change over release + 3 s
0.014 m. `dotnet test`: Data 698/698, Sim 1781/1781.

**Found during review, fixed here (not in the task doc):**

- `HoldPieceOnSurface` added its own sphere clearance, a third copy of the rest rule. The first live booster drop
  rested 0.37 m above the deck (`aboveDeck` 4.18 against box clearance 3.81). It now calls `PieceClearance`.
- `RigidClearanceBelowCom` (the contact path's "a rigid part touches the ground" test) also used spheres; it now uses
  boxes with wheels, legs and clamps excluded. This is the cause named in the known-bugs "rigid-part graze on every
  frame" entry; re-measured during plan 097:
  the owner's `rover.craft` (save `test`) drove 176.7 m over 5,332 frames with 0 grazes (before: 11,694 of 11,694
  frames). Closed.

**Found, not fixed:** after release the craft tilts slowly. The nose moved 0.183 m sideways after release and
3 s, and 0.214 m a few seconds later, with radial moves of -0.001 m. See known-bugs "Release leaves a few centimetres
of tilt".
