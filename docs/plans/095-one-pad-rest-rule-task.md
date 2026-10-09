# 095 task — everything rests on its part boxes; the screen draws where the sim rests

Read `docs/plans/095-one-pad-rest-rule.md` for context. Read before writing code:

- `AGENTS.md` (hard rules; C# 9 under `unity/`; "Never compare floats with ==")
- `sim/Physics/VesselCollisionShape.cs`: `Derive` (level 3, how a part's `DragCube` becomes a sphere),
  `LowestPointAlong`, `ClearanceBelowCentre`; `CraftAssembly.AssemblyToBodyPosition` and `ComputeCom`
- `sim/Presentation/DemoFreePlaySession.cs`: `DescribePartRestHeights` (the investigation's box maths, already
  correct and matched against rendered meshes; reuse it, do not re-derive), `LowestPointBelowComMetres`,
  `GroundClearance`, `PadRestBodyFixedPosition`, `RepinPrimaryToPad`, `PinToPad`, `RestingSurfaceRadius`,
  `TryApplySurfaceHold` region (~5380-5480), every reader of `AftClearance` (grep) and the spawn paths around
  lines 2460-2560 and 3460/3560 that set it, `GetVesselCollisionSpheres`
- `sim/Presentation/DemoFreePlaySession.Clamp.cs` (`_launchClampPartNames`, `IsClampAttached`, `HoldClampedPose`)
- `sim/Presentation/DemoFreePlaySession.Debris.cs` (`PieceClearance`, `SurfaceRadiusUnder`)
- `sim/Vessel/CraftSpawn.cs` (`ToSurface`, how `AftClearance` places the pad spawn)
- Tests to copy for fixtures: grep `tests/Periapsis.Sim.Tests` for `PadRestBodyFixedPosition`, `LowestPointBelowComMetres`
  and `KspCorpus.InstallRoot` (stock-craft corpus tests)

## Milestone 1 — the box rule (sim)

1. `VesselCollisionShape`: a static function returning how far the lowest part box reaches below the CoM along `up` at
   `attitude` (nullable, null when no part has a cube), given parts, the part-extents map and an optional set of
   excluded part names. Box per part: centre = part position + part rotation applied to `cube.Centre`, minus the CoM;
   reach = Σ over the three part axes (part rotation applied to unit X/Y/Z) of |axis·up| × extent/2. Every vector goes
   through `AssemblyToBodyPosition` then `attitude.Rotate`, exactly as `DescribePartRestHeights` does. A part without
   a cube contributes its origin. Floor the result at 0, as `ClearanceBelowCentre` does.
2. Session:
   - `LowestPointBelowComMetres(up)`: the box function with launch-clamp names excluded; fall back to the sphere
     clearance, then `AftClearance`, as today.
   - A pad rest clearance property: the box clearance at the craft's current attitude along the pad's up, clamps
     excluded, cached against the primary's `AssemblyParts` list reference (a new list = re-measure). Fall back to
     `AftClearance` when there are no extents or no parts.
   - `PadRestBodyFixedPosition` uses that clearance. `PinToPad` uses `PadRestBodyFixedPosition` instead of writing the
     sum again. Make sure every pad spawn path ends at `PadRestBodyFixedPosition` (the clamped hold included), and that
     the clearance is valid at spawn time (attitude and parts set before it is first read). If the spawn cannot read
     it, re-pin after spawn and say why in a comment.
   - `PieceClearance` uses the box function (clamps excluded too).
   - Keep `AftClearance` itself (spawn, runway and fallbacks use it). Keep `DescribePartRestHeights`.
3. Tests, new file `tests/Periapsis.Sim.Tests/RestRule095Tests.cs`:
   - Box function: unrotated 1×2×1 box at the CoM reaches 1.0; the same part rotated 90° about X reaches 0.5; rotated
     by 30° about Z reaches cos30×1 + sin30×0.5; an excluded name contributes nothing; a part with no cube contributes
     its origin; result never negative.
   - Session on a toy craft with extents: a craft spawned on the pad has CoM radius = deck + box clearance (assert
     against a number you compute by hand from the fixture, not by calling the function under test).
   - Corpus (guarded by `KspCorpus.InstallRoot == null` early return): stock `Kerbal X` spawned on the pad. Pad rest
     clearance within 0.05 m of `AftClearance` (they agree on this craft; see the plan's table). After releasing the
     clamps at zero throttle and stepping 3 s, the primary's radius changed by < 0.05 m.
   - Run `dotnet test Periapsis.sln`. Fix any test that pinned sphere-based clearances only if the new value is the box
     value. Say in the report which tests changed and why.

Stop after Milestone 1 and report. Do not commit, do not run sync-plugins, do not use the Unity Editor.

## Milestone 2 — no ground residual (Unity)

1. `PartVesselRenderer`: delete the ground residual (the per-vessel and per-part dictionaries, the measurement in
   `RebuildChildren`, `MeasureLowestRenderedZ`/`AccumulateLowestZ` if nothing else uses them, the stale pruning, the
   root shift in `PoseRoot`, `GetGroundResidualMetres`). Replace the long comments that described it with one line
   saying the root is drawn at the sim CoM, which already rests the craft on its part boxes (plan 095).
2. `RenderVesselSnapshot.AftClearanceMetres` and its computation in `SimPresentationAdapter`: delete if nothing else
   reads them (grep `tests/` too).
3. `PeriapsisHarness`: drop the residual from `PartJumpReport` and `RestHeights`. Add `ReleaseReport(double seconds)`:
   requires a clamped craft on the pad. Mark part positions, sets zero throttle, stage until the clamps are released,
   step `seconds` (StepSim, 0.02), and report the primary's radial CoM move, `PartJumpReport(6)` and
   `RestHeights(0, 6)`.
4. C# 9 only. No raw newlines in string literals.

Stop after Milestone 2 and report. Do not commit.

## Acceptance

- [x] Box function and tests as listed; `dotnet test Periapsis.sln` green (counts in the report)
- [x] `LowestPointBelowComMetres`, pad rest and `PieceClearance` all use it; clamps excluded
- [x] Ground residual gone from the renderer and the harness; `AftClearanceMetres` gone if unused
- [x] `ReleaseReport` exists and is callable from `Unity_RunCommand` (positive compile check, done by the reviewer)
