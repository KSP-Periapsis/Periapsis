# Task 1721: breakable deployables meet the cascade at their box

Read `docs/plans/1721-deployable-arm-impact-point.md` for the full context and the measurements.

## Source files to read

- `sim/Presentation/DemoFreePlaySession.cs`: `ResolveImpactCascade` (the sphere-to-point conversion), `PrimaryPartBoxesByInstanceId`, `DeployableResistance` (`DemoFreePlaySession.Deployables.cs`).
- `sim/Physics/VesselCollisionShape.cs`: `BoxClearanceBelowCentre` (the plan 095 box rule this mirrors), `Derive` (the bounding sphere that is replaced).
- `sim/Physics/ImpactResolution.cs`: `Resolve` (height = centre along the normal minus radius; closing = minus velocity along the normal).

## Implementation blocks

1. `VesselCollisionShape`: `BoxSupportAlong(rotation, cube, normal, toFrame)` returns the box's half sides projected on the normal. `BoxLowestPoint(part, cube, centreOfMass, normal, toFrame)` returns a radius-0 sphere at the box centre minus that support.
2. `DemoFreePlaySession.ResolveImpactCascade`: for a sphere that is `Narrowable`, has a primary part with a box, and whose part has a `DeployableResistance`, use `BoxLowestPoint`. Every other sphere is converted as before.
3. `DemoFreePlaySession.PrimaryPartBoxesByInstanceId`: the primary vessel's parts that have an extent, by instance id.
4. `tests/Periapsis.Sim.Tests/DeployablePadRestTests.cs`: the arm's cascade point and the box support, pure tests with the measured arm box.

## Acceptance criteria

- [ ] `BoxLowestPoint` on the arm box (centre (-1.21, -4.23, 0.10), extent (12.86, 14.43, 13.73), identity rotation, up +Y) gives a point 11.445 m below the centre of mass, radius 0.
- [ ] That point is more than 4 m above the bounding sphere's bottom (-16.08 m).
- [ ] The support along +Y for the arm turned 90 degrees about X is 6.865 m.
- [ ] Stock crash tests (`GroundCrashBreakup729Tests`, the impact tests) pass unchanged: the gate leaves non-deployable parts on their spheres.
- [ ] `sim` and `godot` build with no new warnings.

## Implementation notes

- Keep the frame handling in `ResolveImpactCascade`: a point is converted through the same `ToTargetFrame` as a sphere centre, and the normal is already in the target frame.
- The new helpers are pure and take the frame mapping as a delegate, so they stay testable without a session.
- No new per-frame work: the box map is built once per cascade call, and cascades run only on touch events.
